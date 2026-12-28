using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace NextORM.Core;

/// <summary>The label of one canonical token in a raw-shape stream.</summary>
internal enum RawShapeTokenKind : byte
{
    /// <summary>An explicit <see langword="null"/> marker (an absent node, list or value).</summary>
    Null,
    /// <summary>A <see langword="true"/> boolean; no payload or bits follow.</summary>
    True,
    /// <summary>A <see langword="false"/> boolean; no payload or bits follow.</summary>
    False,
    /// <summary>An expression node: the node type is in <c>Bits</c>, the CLR type in the payload.</summary>
    Node,
    /// <summary>A literal constant; two tokens are equal when the values are equal (arrays structurally).</summary>
    Constant,
    /// <summary>The declared type of a constant receiver under a <see cref="MemberExpression"/>.</summary>
    OwnerType,
    /// <summary>A member, method, constructor, indexer or operator the node carries.</summary>
    Symbol,
    /// <summary>A lambda/block parameter: only its CLR type participates in equality.</summary>
    Parameter,
    /// <summary>A list count (or another integer dimension).</summary>
    Count,
    /// <summary>A primitive/enum scalar, compared by its bit pattern.</summary>
    Scalar,
    /// <summary>A scalar whose bit pattern does not fit an <see cref="int"/>.</summary>
    Scalar64,
    /// <summary>A <see cref="double"/> compared with <c>==</c> semantics (canonical zero; no NaN).</summary>
    Double,
    /// <summary>
    /// A <see cref="double"/> value that never equals any other token, including itself. Encodes the
    /// legacy <c>==</c> comparison of NaN fields without falling back to the legacy plan comparer.
    /// </summary>
    NeverEqual,
    /// <summary>A string, compared by value.</summary>
    Text,
    /// <summary>A CLR <see cref="Type"/>, compared by identity.</summary>
    Type,
    /// <summary>An object compared with <see cref="object.Equals(object)"/>.</summary>
    Object,
    /// <summary>An object compared by reference identity.</summary>
    Reference,
    /// <summary>Starts one expression field; makes field boundaries explicit in the flat stream.</summary>
    ExpressionStart,
    /// <summary>Ends one expression field.</summary>
    ExpressionEnd,
    /// <summary>Starts one nested union/CTE descriptor; makes nested boundaries explicit.</summary>
    NestedStart,
    /// <summary>Ends one nested union/CTE descriptor.</summary>
    NestedEnd,
    /// <summary>A string compared with <see cref="StringComparison.OrdinalIgnoreCase"/> (column lists).</summary>
    TextIgnoreCase,
    /// <summary>
    /// An object compared by reference identity but excluded from the bucket fingerprint. Used for
    /// identities that the legacy hash intentionally does not see (for example a projection converter
    /// attached after preparation, whose legacy column hash is already frozen).
    /// </summary>
    EqualityReference,
    /// <summary>
    /// A prepared query-component descriptor, compared with
    /// <see cref="IQueryComponentDescriptor.StructurallyEquals"/> and hashed by
    /// <see cref="IQueryComponentDescriptor.StructuralHash"/>. This is exactly the legacy
    /// <c>ComponentsEqual</c>/<c>GetHashCodeCore</c> contract for prepared descriptors.
    /// </summary>
    Descriptor,
    /// <summary>Raw-only fast frame for <c>x =&gt; x.Member</c> projection roots; never in prepared packed streams.</summary>
    FastLambdaProjection,
    /// <summary>Raw-only fast condition frame for a member compared with
    /// <c>SqlFunctions.Parameter&lt;T&gt;(int)</c>; never in prepared packed streams.</summary>
    FastLambdaComparison,
    /// <summary>Raw-only fast condition frame for a simple member compared with an <see cref="int"/>
    /// literal (for example <c>x =&gt; x.Id == 7</c>, either orientation; the orientation is in
    /// <c>Bits</c>). Distinct from <see cref="RawShapeTokenKind.FastLambdaComparison"/>: a positional
    /// parameter is never equal to a literal. Never in prepared packed streams.</summary>
    FastLambdaLiteralComparison,
    /// <summary>An authored subtree already consumed by an applied child's preparation (#535 cycle 2):
    /// the parent emission reuses that ownership instead of visiting the subtree again. The payload is the
    /// subtree root type and the bits its node type; the child's own emission carries the discriminating
    /// clause tokens.</summary>
    AppliedChildConsumed,
    /// <summary>A navigation alias, identified by its CLR type and ordinal in this command.</summary>
    NavigationParameter,
}

/// <summary>
/// One canonical token of a raw shape. Value type only, so a stored stream holds neither a delegate nor
/// a captured value except the literal payload the old descriptor already retained.
/// </summary>
internal readonly struct RawShapeToken : IEquatable<RawShapeToken>
{
    public RawShapeToken(RawShapeTokenKind kind, object? payload = null, long bits = 0)
    {
        Kind = kind;
        Payload = payload;
        Bits = bits;
    }

    public RawShapeTokenKind Kind { get; }

    /// <summary>The type/symbol/value of the token, depending on <see cref="Kind"/>.</summary>
    public object? Payload { get; }

    /// <summary>A numeric dimension (node type, enum value, count or scalar bit pattern).</summary>
    public long Bits { get; }

    public bool Equals(RawShapeToken other)
    {
        if (Kind != other.Kind)
            return false;

        // NaN fields compare with == in the legacy comparer, so they never match. The token keeps that
        // semantic without sending the whole graph to the legacy fallback.
        if (Kind == RawShapeTokenKind.NeverEqual)
            return false;

        return Kind switch
        {
            // The structural rule of ExpressionPlanEqualityComparer.CompareConstant.
            RawShapeTokenKind.Constant => StructuralValueEquals(Payload, other.Payload),
            // Closure/receiver identities are exact instances, never value-equal lookalikes.
            RawShapeTokenKind.Reference or RawShapeTokenKind.EqualityReference
                => ReferenceEquals(Payload, other.Payload),
            // The prepared descriptor contract: StructurallyEquals is the exact legacy comparison.
            RawShapeTokenKind.Descriptor => Payload is IQueryComponentDescriptor left
                && other.Payload is IQueryComponentDescriptor right
                && left.StructurallyEquals(right),
            RawShapeTokenKind.TextIgnoreCase => string.Equals(
                (string?)Payload, (string?)other.Payload, StringComparison.OrdinalIgnoreCase),
            _ => Bits == other.Bits && PayloadEquals(Payload, other.Payload),
        };
    }

    public override bool Equals(object? obj) => obj is RawShapeToken other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            // The payload component is zero for every kind when the payload is null and for
            // EqualityReference by design, so those tokens skip the mix entirely; only a non-zero
            // Bits still folds in. Equal tokens keep equal hashes: every branch here is a pure
            // function of Kind/Payload/Bits and collisions only defer to Equals.
            var hash = (int)Kind * 397;
            if (Payload is not null)
            {
                hash ^= (Kind switch
                {
                    RawShapeTokenKind.Constant => StructuralValueHash(Payload),
                    RawShapeTokenKind.Reference => RuntimeHelpers.GetHashCode(Payload),
                    // Equality-only identity: keep it out of the bucket fingerprint on purpose.
                    RawShapeTokenKind.EqualityReference => 0,
                    // The legacy prepared-component hash: one structural hash per descriptor.
                    RawShapeTokenKind.Descriptor => Payload is IQueryComponentDescriptor descriptor
                        ? descriptor.StructuralHash
                        : 0,
                    RawShapeTokenKind.TextIgnoreCase => Payload is string text
                        ? StringComparer.OrdinalIgnoreCase.GetHashCode(text)
                        : 0,
                    _ => Payload.GetHashCode(),
                });
            }

            return Bits == 0 ? hash : hash * 397 ^ (int)(Bits ^ (Bits >> 32));
        }
    }

    // Packed fingerprints are bucket selectors, not equality proofs. In particular, an arbitrary
    // descriptor or constant may have process-local equality/hash state. Leave those payloads
    // to the existing token comparison instead of feeding their runtime hashes into the bucket.
    internal void AddToPackedFingerprint(ref int hash)
    {
        Mix(ref hash, (int)Kind);
        if (Kind is not (RawShapeTokenKind.Constant or RawShapeTokenKind.Reference
            or RawShapeTokenKind.EqualityReference or RawShapeTokenKind.Descriptor
            or RawShapeTokenKind.TextIgnoreCase))
        {
            Mix(ref hash, unchecked((int)(Bits ^ (Bits >> 32))));
        }

        switch (Kind)
        {
            case RawShapeTokenKind.Text:
                AddText(ref hash, (string?)Payload);
                break;
            case RawShapeTokenKind.Node:
            case RawShapeTokenKind.OwnerType:
            case RawShapeTokenKind.Parameter:
            case RawShapeTokenKind.Type:
            case RawShapeTokenKind.AppliedChildConsumed:
            case RawShapeTokenKind.NavigationParameter:
                AddText(ref hash, (Payload as Type)?.Name);
                break;
            case RawShapeTokenKind.Symbol:
                if (Payload is MemberInfo member)
                {
                    AddText(ref hash, member.DeclaringType?.Name);
                    AddText(ref hash, member.Name);
                }
                break;
        }
    }

    private static void AddText(ref int hash, string? value)
    {
        Mix(ref hash, value?.Length ?? -1);
        if (value is not null)
            foreach (var character in value)
                Mix(ref hash, character);
    }

    private static void Mix(ref int hash, int value) => hash = unchecked((hash ^ value) * 16777619);

    public override string ToString() => $"{Kind}:{Payload}:{Bits}";

    // The default-arm payload equality: object.Equals resolved without the call for the cases it
    // settles by reference. The same instance (symbols, types, both null) matches, a single null
    // never does, and distinct non-null payloads defer to the left operand's Equals, exactly as
    // object.Equals dispatches.
    private static bool PayloadEquals(object? left, object? right)
        => ReferenceEquals(left, right)
            || (left is not null && right is not null && left.Equals(right));

    /// <summary>
    /// The constant equality of <see cref="ExpressionPlanEqualityComparer"/>:
    /// <see cref="object.Equals(object, object)"/> first, then structural equality for arrays and other
    /// <see cref="IStructuralEquatable"/> values.
    /// </summary>
    internal static bool StructuralValueEquals(object? left, object? right)
        => Equals(left, right)
            || (left is IStructuralEquatable structural
                && structural.Equals(right, StructuralComparisons.StructuralEqualityComparer));

    /// <summary>Hash consistent with <see cref="StructuralValueEquals"/>.</summary>
    internal static int StructuralValueHash(object? value)
    {
        if (value is null)
            return 0;

        return value is IStructuralEquatable structural
            ? structural.GetHashCode(StructuralComparisons.StructuralEqualityComparer)
            : value.GetHashCode();
    }
}

/// <summary>The clause a scanned expression belongs to. The value-list eligibility rules depend on it.</summary>
internal enum RawExpressionField
{
    /// <summary>Any clause other than the filter, the projection or the grouping key.</summary>
    Other,
    /// <summary>The filter (the WHERE body).</summary>
    Condition,
    /// <summary>The projection.</summary>
    Projection,
    /// <summary>The grouping key.</summary>
    Group,
}

/// <summary>
/// Why a raw graph cannot be published as a reusable recipe. The merged scan reports the same gates as
/// the former standalone closure scan.
/// </summary>
[Flags]
internal enum RawScanFlags
{
    /// <summary>The graph is publishable.</summary>
    None = 0,
    /// <summary>A captured <see cref="QueryCommand"/> can change the rendered statement by itself.</summary>
    CapturedCommand = 1,
    /// <summary>A constant payload is not an immutable SQL value and would make the recipe own it.</summary>
    UnsupportedConstant = 2,
    /// <summary>A value list needs the fresh preparation (the raw key cannot describe its layout).</summary>
    UnpublishableValueList = 4,
    /// <summary>A node whose SQL meaning is not keyed by the comparator (an unkeyed function/shape).</summary>
    UnkeyedSqlShape = 8,
    /// <summary>
    /// An opaque <see cref="System.Linq.Expressions.ExpressionType.Extension"/> node. The renderer has no
    /// SQL form for it, so the prepared IR keeps the legacy route instead of retaining an arbitrary
    /// extension payload in the stored key.
    /// </summary>
    OpaqueExtension = 16,
}

/// <summary>
/// Emits the canonical token stream of a raw expression graph with the equality semantics of
/// <see cref="ExpressionPlanEqualityComparer"/>: node kind and CLR type, symbols, literal values,
/// parameter types, and the constant-receiver special case (only its declared type, never its value).
/// The stream is materialised once on publication. A warm probe emits the same tokens from the fresh
/// graph in one walk, either hashing them or comparing them with the stored array; it never allocates a
/// second token array, and no comparer re-walks the stored expression tree.
/// <para>
/// The same walk also collects the captured receiver identities (the raw bucket partition) and the
/// invocation capture slots, and evaluates the publishability gates, so a warm probe performs exactly
/// one expression traversal instead of a token walk plus a standalone closure scan.
/// </para>
/// </summary>
internal sealed partial class ShapeTokenWriter
{
    [ThreadStatic] private static ShapeTokenWriter? _hashWriter;
    [ThreadStatic] private static ShapeTokenWriter? _compareWriter;
    [ThreadStatic] private static ShapeTokenWriter? _rawMaterializeWriter;
    [ThreadStatic] private static ShapeTokenWriter? _analysisWriter;
    private ShapeTokenWriter? _nextFree;
    private int _freeDepth;

    // The one retained-capacity bound for a pooled analysis writer: a build whose any builder grew
    // past it drops the whole writer on return (the next rent allocates a fresh one at initial sizes)
    // instead of pinning oversized arrays on the thread for the thread's lifetime.
    private const int MaxRetainedCapacity = 1024;

    private readonly List<RawShapeToken>? _tokens;
    private RawShapeToken[]? _expected;
    // Packed build/compare streams: a stored key keeps only these three arrays.
    private List<byte>? _packedKinds;
    private List<int>? _packedInts;
    private List<long>? _packedLongs;
    private List<int>? _packedPayloadIndices;
    private List<object?>? _packedPayloads;
    private Dictionary<object, int>? _packedPayloadIndex;
    private PackedShapeTokens? _packedExpected;
    private int _packedIntCursor;
    private int _packedLongCursor;
    private int _packedPayloadCursor;
    // Bound lambda parameters, in lexical order. The comparer's ParameterScope rejects a nested lambda
    // that reuses an outer ParameterExpression instance; such a graph has no reusable raw identity.
    private readonly List<ParameterExpression> _parameters = new(4);
    // Active lambda declarations and parameter-reference identities used only to expose
    // decoded lambda operands to the SQL compiler; shape equality still compares parameter types only.
    private readonly List<(ParameterExpression Parameter, int Id)> _lambdaParameterStack = new(4);
    private int _nextLambdaParameterId;
    internal Dictionary<int, LambdaParameterInfo[]>? LambdaDeclarations { get; private set; }
    internal Dictionary<int, int>? LambdaReferences { get; private set; }
    // Captured receiver identities (the bucket partition), the live invocation handles and the
    // publication capture slots, in occurrence order. Only a capture walk fills them.
    private readonly List<object?> _closures = new(4);
    private readonly List<object?> _handles = new(4);
    private readonly List<ShapeCapture> _captures = new(4);
    // The member chain from the current expression root to the innermost member whose receiver is a
    // captured constant, so a capture slot records the full read path.
    private readonly List<MemberExpression> _chain = new(4);
    private XxHash32 _hash;
    private int _packedFingerprint;
    private int _cursor;
    private bool _mismatch;
    private bool _collect;
    private bool _keyByReceiverType;
    private bool _gateScan;
    private bool _recordCaptures;
    // A prepared-command probe records the live receivers (the invocation handles) without the raw
    // bucket partition: the prepared key compares captured receivers by declared type only, so the
    // closure-identity tokens are neither needed nor collected.
    private bool _recordHandles;
    private bool _scanOnly;
    // Prepared-command streams (packed build, prepared hash, packed compare) encode a captured
    // QueryCommand recursively instead of gating it; the raw recipe streams keep the gate.
    private bool _preparedStream;
    // True between RentAnalysis and ReturnAnalysis: ToPacked keeps (and clears) the packed builder
    // lists for reuse instead of relinquishing them, and ReturnAnalysis pools this writer.
    private bool _buildingAnalysis;
    private RawExpressionField _field;
    private RawScanFlags _scanFlags;
    // Initial WHERE/PREWHERE value-shape observation (#459): armed only around one prepared root
    // (see ArmValueShapeObservation). Null on every other walk, so WriteExpressionRoot-based
    // rebuilds, refreshes and raw/prepared probes never evaluate a captured collection.
    private InValues.ShapeCollector? _valueShapeCollector;
    private QueryCommand? _valueObserverCommand;
    private bool _valueArmed;
    private bool _valueRejectTupleInValues;
    private bool _valueObservationCollect;
    private bool _valueShapeSuppressed;

    private ShapeTokenWriter(bool materialize)
    {
        _tokens = materialize ? new List<RawShapeToken>(64) : null;
        _hash = new XxHash32();
        _hash.Add(0x459);
        _packedFingerprint = 0x459;
    }

    /// <summary>Creates a writer that materialises the stream (the miss/publish path).</summary>
    /// <param name="captureClosures">
    /// Whether the walk records the closure identities, handles and capture slots. A replay rewrite
    /// keeps the identities its source shape already verified.
    /// </param>
    public static ShapeTokenWriter CreateBuild(bool captureClosures = true)
    {
        var writer = new ShapeTokenWriter(materialize: true);
        writer.Begin(expected: null, collect: captureClosures, recordCaptures: captureClosures);
        return writer;
    }

    /// <summary>Rents the thread-static allocation-free hash writer for one probe walk.</summary>
    public static ShapeTokenWriter RentHash()
    {
        var writer = _hashWriter ??= new ShapeTokenWriter(materialize: false);
        writer.Begin(expected: null, collect: true, recordCaptures: false);
        return writer;
    }

    /// <summary>
    /// Rents the thread-static materialising writer for a raw-shape probe walk: closure identities
    /// and handles are collected exactly like <see cref="RentHash"/>, and the emitted tokens are
    /// retained in the writer's reused list so a following bucket comparison can read them instead
    /// of walking the graph again. The retained list is cleared by the next rent or by
    /// <see cref="ReleaseRawMaterialized"/>.
    /// </summary>
    public static ShapeTokenWriter RentRawMaterialize(bool keyByReceiverType)
    {
        var writer = _rawMaterializeWriter ??= new ShapeTokenWriter(materialize: true);
        writer.Begin(expected: null, collect: true, recordCaptures: false);
        writer._keyByReceiverType = keyByReceiverType;
        return writer;
    }

    /// <summary>
    /// Matches a stored token array against this thread's last materialised raw probe tokens.
    /// Returns <see langword="false"/> when no raw materialised writer exists on this thread.
    /// </summary>
    public static bool TryMatchMaterialized(RawShapeToken[] stored, out bool matches)
    {
        matches = false;
        var tokens = _rawMaterializeWriter?._tokens;
        if (tokens is null)
            return false;

        matches = tokens.Count == stored.Length
            && System.Runtime.InteropServices.CollectionsMarshal.AsSpan(tokens).SequenceEqual(stored);
        return true;
    }

    /// <summary>
    /// Clears this thread's materialised raw probe tokens, releasing every retained token payload.
    /// Called when the owning preparation releases its probe handles.
    /// </summary>
    public static void ReleaseRawMaterialized() => _rawMaterializeWriter?._tokens?.Clear();

    /// <summary>Creates a builder that writes the compact packed stream instead of the token array.</summary>
    /// <param name="recordCaptures">
    /// Whether the same walk records the publication capture slots (types, member paths and parameter
    /// names) the normal hit binder reads through. A key-only build leaves them out.
    /// </param>
    public static ShapeTokenWriter CreatePackedBuild(bool recordCaptures = false)
    {
        var writer = new ShapeTokenWriter(materialize: false);
        writer.ResetPackedBuilders();
        writer.Begin(expected: null, collect: false, recordCaptures, recordHandles: false);
        writer._preparedStream = true;
        writer._gateScan = true;
        return writer;
    }

    /// <summary>Whether this writer is in a rented command-level analysis build (see <see cref="RentAnalysis"/>).</summary>
    internal bool BuildingAnalysis => _buildingAnalysis;
    internal readonly record struct ExpressionRoot(Expression Source, PackedShapeTokens.Cursor Start);
    internal List<ExpressionRoot>? Roots { get; private set; }
    internal List<(QueryCommand Command, QueryAnalysis Analysis)>? Children { get; private set; }
    private List<MemberExpression>? _slotSources;
    internal List<MemberExpression> SlotSources => _slotSources ??= [];

    /// <summary>
    /// Rents the thread-local reusable packed builder for one command-level preparation analysis:
    /// no closure identities are collected, but capture slots and live handles are recorded, and the
    /// walk runs as a prepared, gate-scanning stream. The slot is taken on rent, so a recursive
    /// (reentrant) rent allocates a distinct writer instead of borrowing the live one's identity;
    /// <see cref="ReturnAnalysis"/> offers the writer back to the slot. The rented writer's packed
    /// lists and payload dictionary survive <see cref="ToPacked"/> (cleared, for the next build)
    /// instead of being relinquished, while the arrays <see cref="ToPacked"/> returns stay immutable
    /// copies owned by the packed stream.
    /// </summary>
    internal static ShapeTokenWriter RentAnalysis()
    {
        var writer = _analysisWriter;
        if (writer is null)
            writer = new ShapeTokenWriter(materialize: false);
        else
        {
            _analysisWriter = writer._nextFree;
            writer._nextFree = null;
            writer._freeDepth = 0;
        }

        writer.ResetPackedBuilders();
        writer.Begin(expected: null, collect: false, recordCaptures: true, recordHandles: true);
        writer._preparedStream = true;
        writer._gateScan = true;
        writer._keyByReceiverType = false;
        writer._buildingAnalysis = true;
        writer.ResetPlanObservation();
        return writer;
    }

    /// <summary>
    /// Returns a writer rented by <see cref="RentAnalysis"/> to the thread-local slot. Always clears
    /// every retained reference first — including on a failed build returned from a finally block — so
    /// a pooled writer holds no captured payload, handle or capture slot while it waits. Mode flags
    /// and field state are not reset here: <see cref="Begin"/> re-establishes them on the next rent;
    /// only <c>_buildingAnalysis</c> is cleared, because it gates re-pooling and <see cref="End"/> routing.
    /// A writer whose builders grew past <see cref="MaxRetainedCapacity"/> is dropped whole instead of
    /// pooled, and a second return, or a return while a recursive rent holds the slot, never overwrites it.
    /// </summary>
    internal void ReturnAnalysis()
    {
        var wasBuildingAnalysis = _buildingAnalysis;
        _lowering?.Reset();
        _installedAliases = null;
        _buildingAnalysis = false;
        _unifiedTraversalActive = false;
        TraversalClause = "expression";
        _traversedRoots?.Clear();
        ClearOuterSlices();
        _expected = null;
        _packedExpected = null;
        ResetPackedBuilders();
        _tokens?.Clear();
        _parameters.Clear();
        _closures.Clear();
        _handles.Clear();
        _captures.Clear();
        _chain.Clear();
        _valueShapeCollector = null;
        _valueObserverCommand = null;
        _valueArmed = false;
        _valueShapeSuppressed = false;
        _slotSources?.Clear();
        Roots?.Clear();
        Children?.Clear();
        // A parent holds its writer while preparing sources, set operands and CTEs.
        // Keep a bounded free list so a nested rent never aliases an active parent.
        if (wasBuildingAnalysis && (_analysisWriter?._freeDepth ?? 0) < 8 && !ExceedsRetainedCapacity())
        {
            _nextFree = _analysisWriter;
            _freeDepth = (_nextFree?._freeDepth ?? 0) + 1;
            _analysisWriter = this;
        }
    }

    // The one packed builder set: created on a fresh writer and cleared for reuse on a pooled one
    // and mid-build by ToPacked, which leaves the accumulated captures, handles, slot sources and
    // roots untouched so a caller can emit QueryAnalysis.Body and then the Shape wrapper over them.
    // Resets the payload table to its index-0 null entry and the packed cursors to a fresh stream.
    private void ResetPackedBuilders()
    {
        ComputedSources = null;
        ConvertedBranchSources = null;
        LambdaDeclarations = null;
        LambdaReferences = null;
        _lambdaParameterStack.Clear();
        _nextLambdaParameterId = 0;
        (_packedKinds ??= new List<byte>(64)).Clear();
        (_packedInts ??= new List<int>(32)).Clear();
        (_packedLongs ??= new List<long>(0)).Clear();
        (_packedPayloadIndices ??= new List<int>(32)).Clear();
        _packedPayloads ??= new List<object?>(32);
        _packedPayloads.Clear();
        _packedPayloads.Add(null);
        (_packedPayloadIndex ??= new Dictionary<object, int>(ReferenceEqualityComparer.Instance)).Clear();
        _packedIntCursor = 0;
        _packedLongCursor = 0;
        _packedPayloadCursor = 0;
        _cursor = 0;
    }

    private bool ExceedsRetainedCapacity()
        => _packedKinds is { Capacity: > MaxRetainedCapacity }
            || _packedInts is { Capacity: > MaxRetainedCapacity }
            || _packedLongs is { Capacity: > MaxRetainedCapacity }
            || _packedPayloadIndices is { Capacity: > MaxRetainedCapacity }
            || _packedPayloads is { Capacity: > MaxRetainedCapacity }
            || _packedPayloadIndex is { Capacity: > MaxRetainedCapacity }
            || _tokens is { Capacity: > MaxRetainedCapacity }
            || _parameters is { Capacity: > MaxRetainedCapacity }
            || _closures is { Capacity: > MaxRetainedCapacity }
            || _handles is { Capacity: > MaxRetainedCapacity }
            || _captures is { Capacity: > MaxRetainedCapacity }
            || _chain is { Capacity: > MaxRetainedCapacity }
            || _slotSources is { Capacity: > MaxRetainedCapacity }
            || Roots is { Capacity: > MaxRetainedCapacity }
            || Children is { Capacity: > MaxRetainedCapacity };

    /// <summary>Rents the thread-static allocation-free compare writer for one probe walk.</summary>
    public static ShapeTokenWriter RentCompare(RawShapeToken[] expected)
    {
        var writer = TakeCompareWriter();
        writer.Begin(expected, collect: false, recordCaptures: false);
        return writer;
    }

    /// <summary>Rents the compare writer for one probe walk against a stored packed stream.</summary>
    public static ShapeTokenWriter RentCompare(PackedShapeTokens expected)
    {
        var writer = TakeCompareWriter();
        writer.Begin(expected: null, collect: false, recordCaptures: false);
        writer._preparedStream = true;
        writer._gateScan = true;
        writer._packedExpected = expected;
        return writer;
    }

    // Payload equality can re-enter the planner. Never lend a live comparison cursor twice.
    private static ShapeTokenWriter TakeCompareWriter()
    {
        var writer = _compareWriter;
        _compareWriter = null;
        return writer ?? new ShapeTokenWriter(materialize: false);
    }

    /// <summary>
    /// Creates a capture-slot scan: it walks the graph exactly like the token writer but emits no
    /// tokens and collects no closure identities, only the publication capture slots. Used once on a
    /// miss to build the invocation binder for the replay shape.
    /// </summary>
    public static ShapeTokenWriter CreateCaptureScan()
    {
        var writer = new ShapeTokenWriter(materialize: false);
        writer.Begin(expected: null, collect: false, recordCaptures: true);
        writer._scanOnly = true;
        return writer;
    }

    private void Begin(RawShapeToken[]? expected, bool collect, bool recordCaptures, bool recordHandles = false)
    {
        _expected = expected;
        _packedExpected = null;
        _packedIntCursor = 0;
        _packedLongCursor = 0;
        _packedPayloadCursor = 0;
        _tokens?.Clear();
        _parameters.Clear();
        _lambdaParameterStack.Clear();
        _nextLambdaParameterId = 0;
        LambdaDeclarations = null;
        LambdaReferences = null;
        _closures.Clear();
        _handles.Clear();
        _captures.Clear();
        _chain.Clear();
        _hash = new XxHash32();
        _hash.Add(0x459);
        _packedFingerprint = 0x459;
        _cursor = 0;
        _mismatch = false;
        _collect = collect;
        _gateScan = false;
        _recordCaptures = recordCaptures;
        _recordHandles = recordHandles;
        _scanOnly = false;
        _preparedStream = false;
        _buildingAnalysis = false;
        _field = RawExpressionField.Other;
        _scanFlags = RawScanFlags.None;
        _valueShapeCollector = null;
        _valueObserverCommand = null;
        _valueArmed = false;
        _valueShapeSuppressed = false;
    }

    /// <summary>Releases the stored stream and parameter references held by a rented writer.</summary>
    public void End()
    {
        // An analysis writer is pooled by ReturnAnalysis (which keeps its packed builders for reuse);
        // routing End through it keeps the pooled-slot bookkeeping in one place.
        if (_buildingAnalysis)
        {
            ReturnAnalysis();
            return;
        }

        var comparing = _expected is not null || _packedExpected is not null;
        _expected = null;
        _packedExpected = null;
        _packedKinds = null;
        _packedInts = null;
        _packedLongs = null;
        _packedPayloadIndices = null;
        _packedPayloads = null;
        _packedPayloadIndex = null;
        _parameters.Clear();
        _closures.Clear();
        _handles.Clear();
        _captures.Clear();
        _chain.Clear();
        _valueShapeCollector = null;
        _valueObserverCommand = null;
        _valueArmed = false;
        _valueShapeSuppressed = false;
        _collect = false;
        _gateScan = false;
        _recordCaptures = false;
        _recordHandles = false;
        _scanOnly = false;
        _preparedStream = false;
        if (comparing)
            _compareWriter = this;
    }

    /// <summary>The publishability gates observed by this walk.</summary>
    public RawScanFlags ScanFlags => _scanFlags;

    /// <summary>The number of captured receiver identities collected so far.</summary>
    public int ClosureCount => _closures.Count;

    /// <summary>The number of capture slots collected so far.</summary>
    public int CaptureCount => _captures.Count;

    /// <summary>The number of live receivers recorded in occurrence order by a prepared probe walk.</summary>
    public int HandleCount => _handles.Count;

    /// <summary>Copies the recorded live receivers to <paramref name="destination"/> in occurrence order.</summary>
    public void CopyHandlesTo(object?[] destination) => _handles.CopyTo(destination, 0);

    /// <summary>Sets the clause context of the expressions written next.</summary>
    public void SetField(RawExpressionField field) => _field = field;

    /// <summary>
    /// Runs a traversal that only collects captures and gates, without emitting tokens. Used for the
    /// LimitBy/DistinctOn expressions, which the canonical stream compares as whole clauses.
    /// </summary>
    public bool ScanOnly(Expression? node)
    {
        var previous = _scanOnly;
        _scanOnly = true;
        try
        {
            return WriteExpression(node);
        }
        finally
        {
            _scanOnly = previous;
        }
    }

    /// <summary>Takes the capture slots collected since <paramref name="start"/>.</summary>
    public ShapeCapture[]? TakeCaptures(int start)
    {
        var count = _captures.Count - start;
        if (count <= 0)
            return null;

        var captures = new ShapeCapture[count];
        _captures.CopyTo(start, captures, 0, count);
        return captures;
    }

    /// <summary>
    /// Disables capture collection while a nested stream (whose own shape owns its captures) is
    /// written. The returned state restores the outer walk; the pair is allocation-free on purpose,
    /// because it runs for every nested body on the probe path.
    /// </summary>
    public (bool Collect, bool Record) SuppressCaptures()
    {
        var state = (_collect, _recordCaptures);
        _collect = false;
        _recordCaptures = false;
        return state;
    }

    /// <summary>Restores the capture mode saved by <see cref="SuppressCaptures"/>.</summary>
    public void RestoreCaptures((bool Collect, bool Record) state)
    {
        _collect = state.Collect;
        _recordCaptures = state.Record;
    }

    // ---- Initial WHERE/PREWHERE value-shape observation (#459) ----
    // Integration contract with the fused prepared-root traversal (WritePreparedRoot):
    //   * the caller arms before the root and disarms after it (see
    //     QueryCommand.QueryPreparer.PrepareWhere/PreparePreWhere); arming is per-root and
    //     non-reentrant on one writer — a nested command prepares on its own rented writer;
    //   * the traversal calls ObserveValueNode(node) when it EMITS a binary, method-call
    //     or index node, in pre-order (before that node's children), exactly once per occurrence
    //     in the normalised tree, reserving the node's value-site slot at that position; the fused
    //     lowering then calls CompleteValueNode(slot, normalisedNode) with the node its Update
    //     returned, so the recorded descriptor keys on the NORMALISED instance (the one the caller
    //     stores as the prepared condition — partitions key on its collection/lookup subtrees).
    //     Recording only describes sites: no collection is evaluated until the caller finishes the
    //     root and disarms, then evaluates the collector (tuple rejection first);
    //   * arming allocates nothing: the collector is created lazily on the first potential value
    //     site, so a plain WHERE (no in/Contains/index node) never allocates one;
    //   * the traversal must reach every node of the normalised tree even when emitting a token
    //     fails for an earlier node, and must not fast-path a root (the raw fast frames would
    //     skip the subtree entirely);
    //   * nodes of a nested captured-command stream are not this root's nodes: suppress around
    //     such a stream with SuppressValueObservation/RestoreValueObservation (the generic
    //     WriteExpression captured-command branch already does; a prepared child is folded via
    //     AddChild without a traversal, so nothing is observed there anyway);
    //   * the generic WriteExpression also calls ObserveValueNode for binary/method-call/index
    //     nodes, which covers subtrees the fused traversal emits wholesale (normalizer
    //     replacements written via Emit) — those subtrees must not be observed a second time;
    //   * when not armed (every other walk: rebuilds, refreshes, other clauses) ObserveValueNode
    //     is a no-op and no collection is evaluated. The generic WriteExpression child walks do not
    //     short-circuit on an unsupported child, so observer positions in later siblings survive.

    /// <summary>
    /// Arms value-shape observation for exactly one prepared root without allocating the collector:
    /// it is created lazily on the first potential value site (see <see cref="ObserveValueNode"/>),
    /// so a plain WHERE allocates none. Sites are only recorded while armed; the caller evaluates
    /// the disarmed collector after the root is finished.
    /// <paramref name="collect"/> is false for a preparation that skips the plan-key scan: then
    /// only the tuple provider rejection runs at evaluation, and nothing is evaluated or hashed —
    /// but the descriptors are still recorded for the first refresh.
    /// </summary>
    internal void ArmValueShapeObservation(QueryCommand command, bool rejectTupleInValues, bool collect)
    {
        _valueObserverCommand = command;
        _valueRejectTupleInValues = rejectTupleInValues;
        _valueObservationCollect = collect;
        _valueShapeCollector = null;
        _valueShapeSuppressed = false;
        _valueArmed = true;
    }

    /// <summary>
    /// Reserves the value-site slot of one emitted node, in pre-order, and returns its index for
    /// <see cref="CompleteValueNode"/> (-1 when not armed, suppressed, or no collector was needed).
    /// The collector is allocated lazily on the first potential value site only. The generic
    /// <see cref="WriteExpression"/> calls this on already-normalised nodes, so the reservation is
    /// already final there; the fused lowering completes it with the updated node.
    /// </summary>
    public int ObserveValueNode(Expression node)
    {
        if (!_valueArmed || _valueShapeSuppressed)
            return -1;

        var collector = _valueShapeCollector;
        if (collector is null)
        {
            if (!InValues.ShapeCollector.IsPotentialValueSite(node))
                return -1;

            collector = _valueShapeCollector = new InValues.ShapeCollector(
                _valueObserverCommand!, _valueRejectTupleInValues, _valueObservationCollect);
        }

        return collector.Reserve(node, _packedKinds is { } kinds ? kinds.Count - 1 : -1);
    }

    internal int ComputedInstructionIndex => BuildingAnalysis && _packedKinds is { } kinds ? kinds.Count - 1 : -1;

    internal Dictionary<int, ParameterSource>? ComputedSources { get; private set; }
    internal Dictionary<int, ParameterSource>? ConvertedBranchSources { get; private set; }

    internal int BeginLambdaParameters(int instructionIndex, IReadOnlyList<ParameterExpression> parameters)
    {
        if (!BuildingAnalysis || parameters.Count == 0)
            return 0;
        var declarations = new LambdaParameterInfo[parameters.Count];
        for (var i = 0; i < parameters.Count; i++)
        {
            var id = ++_nextLambdaParameterId;
            declarations[i] = new LambdaParameterInfo(id, parameters[i].Name);
            _lambdaParameterStack.Add((parameters[i], id));
        }
        (LambdaDeclarations ??= [])[instructionIndex] = declarations;
        return parameters.Count;
    }

    internal void EndLambdaParameters(int count)
    {
        if (!BuildingAnalysis || count <= 0)
            return;
        if (_lambdaParameterStack.Count >= count)
            _lambdaParameterStack.RemoveRange(_lambdaParameterStack.Count - count, count);
    }

    private int FindActiveLambdaParameterId(ParameterExpression parameter)
    {
        for (var i = _lambdaParameterStack.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(_lambdaParameterStack[i].Parameter, parameter))
                return _lambdaParameterStack[i].Id;
        }
        return -1;
    }

    internal void RecordConvertedBranch(int instruction, Expression? node)
    {
        if (instruction >= 0 && node is not null && BaseExpressionVisitor.IsCompoundValue(node)
            && !InValues.IsStableValueExpression(node) && ParameterSource.TryCreate(node) is { } source)
            (ConvertedBranchSources ??= []).TryAdd(instruction, source);
    }

    private bool WriteCaseBranch(Expression? branch)
    {
        var instruction = ComputedInstructionIndex + 1;
        var written = WriteExpression(branch);
        if (written && BuildingAnalysis)
            RecordConvertedBranch(instruction, branch);
        return written;
    }

    internal void RecordComputedSource(int instruction, Expression node)
    {
        if (instruction >= 0 && QueryAnalysis.IsComputedBindingCandidate(node) && !InValues.IsStableValueExpression(node)
            && ParameterSource.TryCreate(node) is { } source)
            (ComputedSources ??= []).TryAdd(instruction, source);
    }

    /// <summary>
    /// Completes a slot reserved by <see cref="ObserveValueNode"/> with the normalised node the
    /// lowering visitor's <c>Update</c> returned, correcting the descriptor's collection expression
    /// and lookup key to that instance. A no-op for -1 (not armed/suppressed/not a value site).
    /// </summary>
    public void CompleteValueNode(int slot, Expression normalizedNode)
    {
        if (slot >= 0)
            _valueShapeCollector?.Complete(slot, normalizedNode);
    }

    /// <summary>
    /// Disarms value-shape observation and returns the collector for harvesting (<c>null</c> when
    /// the root recorded no potential value site and none was allocated). Also called on
    /// the failure path by the caller's finally, so a pooled writer never retains a collector
    /// (and through it a command or an evaluated partition) between rents.
    /// </summary>
    internal InValues.ShapeCollector? DisarmValueShapeObservation()
    {
        var collector = _valueShapeCollector;
        _valueShapeCollector = null;
        _valueObserverCommand = null;
        _valueArmed = false;
        _valueShapeSuppressed = false;
        return collector;
    }

    /// <summary>
    /// Suspends value-shape observation while a nested stream that is not part of the armed root
    /// is written. The returned state restores the outer walk.
    /// </summary>
    internal bool SuppressValueObservation()
    {
        var suppressed = _valueShapeSuppressed;
        _valueShapeSuppressed = true;
        return suppressed;
    }

    /// <summary>Restores the observation state saved by <see cref="SuppressValueObservation"/>.</summary>
    internal void RestoreValueObservation(bool suppressed) => _valueShapeSuppressed = suppressed;

    /// <summary>
    /// Takes the captures collected since <paramref name="start"/> for one published shape. The arrays
    /// are owned by that shape; nested shapes take their own slices. The borrowed probe view is the
    /// one exception: for a structural (receiver-type-keyed) single capture it may supply its leased
    /// single-element arrays through <paramref name="reusableClosures"/> and
    /// <paramref name="reusableHandles"/>, and those are filled and returned instead of allocating;
    /// ownership stays with the caller's lease, which clears and detaches them on the owned
    /// (<c>ToOwnedProbeShape</c>) conversion. Every other walk allocates owned arrays.
    /// </summary>
    public void TakeClosures(int start, out object?[]? closures, out object?[]? handles, out ShapeCapture[]? captures,
        object?[]? reusableClosures, object?[]? reusableHandles)
    {
        var count = _closures.Count - start;
        if (count <= 0)
        {
            closures = null;
            handles = null;
            captures = null;
            return;
        }

        if (count == 1 && _keyByReceiverType
            && reusableClosures is { Length: 1 } singleClosures
            && reusableHandles is { Length: 1 } singleHandles)
        {
            closures = singleClosures;
            handles = singleHandles;
            closures[0] = _closures[start];
            handles[0] = _handles[start];
        }
        else
        {
            closures = new object?[count];
            handles = new object?[count];
            for (var i = 0; i < count; i++)
            {
                closures[i] = _closures[start + i];
                handles[i] = _handles[start + i];
            }
        }

        if (_recordCaptures && _captures.Count >= _closures.Count)
        {
            captures = new ShapeCapture[count];
            _captures.CopyTo(start, captures, 0, count);
        }
        else
        {
            captures = null;
        }
    }

    /// <summary>The structural hash accumulated over the emitted stream.</summary>
    public int Hash => _hash.ToHashCode();

    /// <summary>Whether a compare-mode writer consumed exactly the expected stream.</summary>
    public bool Matches
        => (_expected is not null || _packedExpected is not null)
            && !_mismatch
            && _cursor == (_expected?.Length ?? _packedExpected!.Count);

    public void AddNull() => Add(new RawShapeToken(RawShapeTokenKind.Null));

    internal void WriteSourceOverrides(FromExpression from)
    {
        var present = from.TableNameOverride is not null || from.SchemaOverride is not null
            || from.DatabaseOverride is not null || from.ServerOverride is not null
            || from.TableExpressionOverride is not null;
        AddBool(present);
        if (!present)
            return;
        AddText(from.TableNameOverride);
        AddText(from.SchemaOverride);
        AddText(from.DatabaseOverride);
        AddText(from.ServerOverride);
        AddText(from.TableExpressionOverride);
    }

    internal void WriteJoinHeader(JoinExpression join)
    {
        AddEnum(join.JoinType);
        // A missing hint list and an empty list have the same join identity.
        var hints = join.TableHints;
        var present = join.Strictness != default || join.IsGlobal || join.JoinHint is not null
            || hints is { Count: > 0 } || join.JoinIntoIdentity is not null;
        AddBool(present);
        if (!present)
            return;
        AddEnum(join.Strictness);
        AddBool(join.IsGlobal);
        AddText(join.JoinHint);
        AddCount(hints?.Count ?? 0);
        if (hints is not null)
        {
            for (var i = 0; i < hints.Count; i++)
                AddText(hints[i]);
        }
        AddObject(join.JoinIntoIdentity);
    }

    public void Add(RawShapeTokenKind kind, object? payload = null, long bits = 0)
        => Add(new RawShapeToken(kind, payload, bits));

    public void Add(RawShapeToken token)
    {
        if (_scanOnly)
            return;

        // Hash-only and materialising probes share this path.
        if (_expected is null && _packedExpected is null && _packedKinds is null)
        {
            _tokens?.Add(token);
            _hash.Add(token.GetHashCode());
            _cursor++;
            return;
        }

        CompareOrPack(token);
    }

    private void CompareOrPack(RawShapeToken token)
    {
        if (_expected is not null)
        {
            if (_cursor >= _expected.Length || !_expected[_cursor].Equals(token))
                _mismatch = true;
        }
        else if (_packedExpected is not null)
        {
            if (_cursor >= _packedExpected.Count
                || !_packedExpected.Read(_cursor, ref _packedIntCursor, ref _packedLongCursor, ref _packedPayloadCursor).Equals(token))
                _mismatch = true;
        }
        else
        {
            _packedKinds!.Add((byte)token.Kind);
            if (PackedShapeTokens.KindHasInt(token.Kind))
                _packedInts!.Add((int)token.Bits);
            else if (PackedShapeTokens.KindHasLong(token.Kind))
                _packedLongs!.Add(token.Bits);
            if (PackedShapeTokens.KindHasPayload(token.Kind))
            {
                var payload = token.Payload;
                if (payload is null)
                {
                    _packedPayloadIndices!.Add(0);
                }
                else
                {
                    if (!_packedPayloadIndex!.TryGetValue(payload, out var index))
                    {
                        index = _packedPayloads!.Count;
                        _packedPayloads.Add(payload);
                        _packedPayloadIndex.Add(payload, index);
                    }

                    _packedPayloadIndices!.Add(index);
                }
            }
            token.AddToPackedFingerprint(ref _packedFingerprint);
        }
        _cursor++;
    }

    public void AddCount(int count) => Add(RawShapeTokenKind.Count, null, count);

    public void AddScalar(long bits) => Add(
        bits is >= int.MinValue and <= int.MaxValue ? RawShapeTokenKind.Scalar : RawShapeTokenKind.Scalar64,
        null, bits);

    public void AddBool(bool value) => Add(value ? RawShapeTokenKind.True : RawShapeTokenKind.False);

    public void AddNullableBool(bool? value)
    {
        AddBool(value.HasValue);
        if (value.HasValue)
            AddBool(value.GetValueOrDefault());
    }

    public void AddInt(int value) => AddScalar(value);

    public void AddNullableInt(int? value)
    {
        AddBool(value.HasValue);
        if (value.HasValue)
            AddInt(value.GetValueOrDefault());
    }

    public void AddEnum<T>(T value) where T : struct, Enum
        => AddScalar(EnumBits(value));

    /// <summary>
    /// Reads the enum's underlying bits without boxing. Equality only needs a stable bit pattern, not a
    /// signed numeric value, so the same enum value always maps to the same token on every mode.
    /// </summary>
    private static long EnumBits<T>(T value) where T : struct, Enum
    {
        if (Unsafe.SizeOf<T>() == 1)
            return Unsafe.As<T, byte>(ref value);
        if (Unsafe.SizeOf<T>() == 2)
            return Unsafe.As<T, ushort>(ref value);
        if (Unsafe.SizeOf<T>() == 4)
            return Unsafe.As<T, uint>(ref value);
        return unchecked((long)Unsafe.As<T, ulong>(ref value));
    }

    public void AddNullableEnum<T>(T? value) where T : struct, Enum
    {
        AddBool(value.HasValue);
        if (value.HasValue)
            AddEnum(value.GetValueOrDefault());
    }

    /// <summary>Adds a non-NaN <see cref="double"/>; zero is canonicalised so <c>-0.0 == 0.0</c>.</summary>
    public void AddDouble(double value)
        => Add(RawShapeTokenKind.Double, null,
            value == 0d ? 0 : BitConverter.DoubleToInt64Bits(value));

    /// <summary>Adds the "never equal" marker for a NaN <see cref="double"/> field.</summary>
    public void AddNeverEqual() => Add(RawShapeTokenKind.NeverEqual);

    public void AddNullableDouble(double? value)
    {
        AddBool(value.HasValue);
        if (value.HasValue)
            AddDouble(value.GetValueOrDefault());
    }

    public void AddText(string? value) => Add(RawShapeTokenKind.Text, value);
    /// <summary>Adds a string compared with <see cref="StringComparison.OrdinalIgnoreCase"/>.</summary>
    public void AddTextIgnoreCase(string value) => Add(RawShapeTokenKind.TextIgnoreCase, value);

    public void AddType(Type? value) => Add(RawShapeTokenKind.Type, value);

    public void AddOwnerType(Type value) => Add(RawShapeTokenKind.OwnerType, value);

    public void AddObject(object? value) => Add(RawShapeTokenKind.Object, value);

    public void AddReference(object? value) => Add(RawShapeTokenKind.Reference, value);
    /// <summary>Adds a reference compared by identity but excluded from the fingerprint.</summary>
    public void AddEqualityReference(object? value) => Add(RawShapeTokenKind.EqualityReference, value);

    /// <summary>Adds a prepared descriptor, compared and hashed by its structural contract.</summary>
    public void AddDescriptor(IQueryComponentDescriptor value) => Add(RawShapeTokenKind.Descriptor, value);

    /// <summary>
    /// Folds a child component's already-built packed stream into this stream: emits the child as one
    /// object token, then appends the child's capture slots and live handles to this writer's, in
    /// order, so the parent's binder reads them exactly where the child would have recorded them.
    /// </summary>
    internal void AddChild(QueryCommand command, PackedShapeTokens child, QueryAnalysis analysis, int count)
    {
        ObserveChildAnalysis(analysis);
        (Children ??= []).Add((command, analysis));
        AddObject(child);
        for (var i = 0; i < count; i++)
        {
            _captures.Add(analysis.Captures[i]);
            _handles.Add(analysis.Handles[i]);
            SlotSources.Add(analysis.SlotSources[i]);
        }
    }

    public void AddSymbolOrNull(object? symbol)
    {
        if (symbol is null)
            AddNull();
        else
            Add(RawShapeTokenKind.Symbol, symbol);
    }

    public RawShapeToken[] ToArray() => _tokens is null ? [] : _tokens.ToArray();

    internal bool CanAdopt(PackedShapeTokens program)
        => program.CanAdopt(CollectionsMarshal.AsSpan(_packedKinds), CollectionsMarshal.AsSpan(_packedInts),
            CollectionsMarshal.AsSpan(_packedLongs), CollectionsMarshal.AsSpan(_packedPayloadIndices),
            CollectionsMarshal.AsSpan(_packedPayloads));

    /// <summary>Materialises the compact packed stream built by this writer.</summary>
    /// <remarks>
    /// On a rented analysis writer (<see cref="BuildingAnalysis"/>) the builder lists and payload
    /// dictionary are reset and kept for the next build instead of being relinquished; the accumulated
    /// captures, handles, slot sources and roots are left untouched, so a caller can emit
    /// <c>QueryAnalysis.Body</c> here and then continue into the Shape wrapper over the same captures.
    /// The arrays handed to the packed stream are copies either way, so a published stream stays
    /// immutable while the writer is reused. Resetting also resets the fingerprint, so tokens written
    /// after this call form a fresh stream. Every other writer keeps the relinquishing behaviour.
    /// </remarks>
    public PackedShapeTokens ToPacked()
    {
        var packed = new PackedShapeTokens(
            _packedKinds?.ToArray() ?? [],
            _packedInts?.ToArray() ?? [],
            _packedLongs?.ToArray() ?? [],
            _packedPayloadIndices?.ToArray() ?? [],
            _packedPayloads?.ToArray() ?? [],
            _packedFingerprint);
        if (_buildingAnalysis)
        {
            ResetPackedBuilders();
            _hash = new XxHash32();
            _hash.Add(0x459);
            _packedFingerprint = 0x459;
        }
        else
        {
            _packedKinds = null;
            _packedInts = null;
            _packedLongs = null;
            _packedPayloadIndices = null;
            _packedPayloads = null;
            _packedPayloadIndex = null;
        }

        return packed;
    }

    /// <summary>
    /// Writes one expression field with explicit boundaries. An absent root emits a single
    /// <see cref="RawShapeTokenKind.Null"/> instead: readers only compare/hash the whole stream
    /// in order, and any present root starts with <see cref="RawShapeTokenKind.ExpressionStart"/>,
    /// so an absent field needs no boundary and leaves the field/scan state untouched.
    /// </summary>
    public bool WriteExpressionRoot(Expression? node)
    {
        if (node is null)
        {
            AddNull();
            return true;
        }

        if (_unifiedTraversalActive && _lowering is not null)
        {
            Add(RawShapeTokenKind.ExpressionStart);
            if (_buildingAnalysis)
            {
                var unifiedStart = new PackedShapeTokens.Cursor(_packedKinds!.Count, _packedInts!.Count,
                    _packedLongs!.Count, _packedPayloadIndices!.Count, _handles.Count);
                (Roots ??= []).Add(new ExpressionRoot(node, unifiedStart));
            }
            RecordTraversalRoot(node);

            var unified = _lowering.LowerRawRoot(node, TraversalClause);
            if (unified is null)
                return false;
            Add(RawShapeTokenKind.ExpressionEnd);
            return _lowering.Complete;
        }

        Add(RawShapeTokenKind.ExpressionStart);
        if (_buildingAnalysis)
        {
            var start = new PackedShapeTokens.Cursor(_packedKinds!.Count, _packedInts!.Count,
                _packedLongs!.Count, _packedPayloadIndices!.Count, _handles.Count);
            (Roots ??= []).Add(new ExpressionRoot(node, start));
        }
        if (TryWriteFastRawLambda(node))
        {
            Add(RawShapeTokenKind.ExpressionEnd);
            return true;
        }

        if (!WriteExpression(node))
            return false;
        Add(RawShapeTokenKind.ExpressionEnd);
        return true;
    }

    // Raw-only fast roots: Projection x=>x.Member; Condition x.Member op SqlFunctions.Parameter<T>(int) or
    // x.Member op <int literal> (either order).
    // Exact typed fixed-arity frames; validate before emitting/recording anything, else general fallback. _field is
    // set before Exp/Condition in every raw WriteTokens mode, so publish/hash/compare agree; prepared excluded.
    private bool TryWriteFastRawLambda(Expression? node)
    {
        if (_preparedStream || _scanOnly || _packedKinds is not null || _packedExpected is not null
            || _parameters.Count != 0 || node is not LambdaExpression lambda
            || _field is not (RawExpressionField.Projection or RawExpressionField.Condition))
            return false;

        var parameter = LambdaParameterReader.Single(lambda);
        if (parameter is null)
            return false;
        if (lambda.Body is MemberExpression projMember && _field == RawExpressionField.Projection
            && projMember.Expression is ParameterExpression projOwner && ReferenceEquals(projOwner, parameter))
        {
            if (_collect && typeof(QueryCommand).IsAssignableFrom(projMember.Type))
                _scanFlags |= RawScanFlags.CapturedCommand;
            Add(new RawShapeToken(RawShapeTokenKind.FastLambdaProjection, lambda.Type, (int)lambda.NodeType));
            Add(RawShapeTokenKind.Parameter, parameter.Type);
            Add(RawShapeTokenKind.Type, projMember.Type);
            AddSymbolOrNull(projMember.Member);
            return true;
        }

        if (_field != RawExpressionField.Condition || lambda.Body is not BinaryExpression binary
            || binary.Method is not null || binary.IsLifted || binary.IsLiftedToNull || binary.Conversion is not null
            || binary.Type != typeof(bool)
            || binary.NodeType is not (ExpressionType.Equal or ExpressionType.NotEqual or ExpressionType.LessThan
                or ExpressionType.LessThanOrEqual or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual))
            return false;

        var swapped = binary.Left is not MemberExpression;
        var member = (swapped ? binary.Right : binary.Left) as MemberExpression;
        var operand = swapped ? binary.Left : binary.Right;
        if (member is null || member.Expression is not ParameterExpression owner || !ReferenceEquals(owner, parameter))
            return false;

        // Decode the operand as either an int literal or a positional parameter. The literal gets its
        // own frame kind, so x.Id == 7 (either orientation, in Bits) never equals the positional
        // x.Id == SqlFunctions.Parameter<int>(7); an int constant needs no immutability gate.
        RawShapeTokenKind frameKind;
        MethodInfo? positionalMethod = null;
        int intValue;
        if (operand is ConstantExpression literal && literal.Type == typeof(int) && literal.Value is int literalValue)
        {
            frameKind = RawShapeTokenKind.FastLambdaLiteralComparison;
            intValue = literalValue;
        }
        else
        {
            // Exact SqlFunctions.Parameter<T>(int) with T == member type: the known-int index needs no
            // IsImmutableSqlConstant call, and the call gates are declaring-type gated away from SqlFunctions.
            if (operand is not MethodCallExpression call || call.Object is not null
                || call.Method.DeclaringType != typeof(SqlFunctions) || call.Method.Name != nameof(SqlFunctions.Parameter)
                || !call.Method.IsGenericMethod || call.Type != member.Type)
                return false;

            var provider = (IArgumentProvider)call;
            if (provider.ArgumentCount != 1 || provider.GetArgument(0) is not ConstantExpression argument
                || argument.Type != typeof(int) || argument.Value is not int index)
                return false;

            frameKind = RawShapeTokenKind.FastLambdaComparison;
            positionalMethod = call.Method;
            intValue = index;
        }

        if (_collect && typeof(QueryCommand).IsAssignableFrom(member.Type))
            _scanFlags |= RawScanFlags.CapturedCommand;
        Add(new RawShapeToken(frameKind, lambda.Type,
            (int)binary.NodeType | (swapped ? 1 << 16 : 0)));
        Add(RawShapeTokenKind.Parameter, parameter.Type);
        Add(RawShapeTokenKind.Type, member.Type);
        AddSymbolOrNull(member.Member);
        if (positionalMethod is not null)
            Add(RawShapeTokenKind.Symbol, positionalMethod);
        AddInt(intValue);
        return true;
    }

    /// <summary>
    /// Writes <paramref name="node"/> and its subtree, or returns <see langword="false"/> when the node
    /// is not one the structural comparer can prove (an unknown node kind or an unprovable parameter
    /// reuse). A failed write aborts the whole shape capture.
    /// </summary>
    public bool WriteExpression(Expression? node)
    {
        if (node is null)
        {
            AddNull();
            return true;
        }

        if (_buildingAnalysis)
            ObservePlanNode(node);
        Add(RawShapeTokenKind.Node, node.Type, (int)node.NodeType);

        switch (node)
        {
            case BinaryExpression binary:
                ObserveValueNode(binary);
                if (binary.NodeType == ExpressionType.ArrayIndex)
                    CheckRowDependentLookup(binary);
                var conversion = binary.Conversion;
                WriteOperator(binary.Method, binary.IsLifted, binary.IsLiftedToNull, conversion is not null);
                // No short-circuit: an unsupported child must not suppress the observer positions
                // of its later siblings (the stream is incomplete either way).
                var binaryWritten = WriteExpression(binary.Left);
                binaryWritten &= WriteExpression(binary.Right);
                if (conversion is not null)
                    binaryWritten &= WriteExpression(conversion);
                return binaryWritten;

            case BlockExpression block:
                return WriteExpressionList(block.Variables)
                    && WriteExpressionList(block.Expressions);

            case ConditionalExpression conditional:
                return WriteExpression(conditional.Test)
                    && WriteCaseBranch(conditional.IfTrue)
                    && WriteCaseBranch(conditional.IfFalse);

            case ConstantExpression constant:
                // The raw recipe cannot own a mutable payload. The prepared IR compares a constant
                // exactly like ExpressionPlanEqualityComparer.CompareConstant (object equality, then
                // structural equality for arrays), so a non-immutable value is representable there.
                if (_collect && !QueryCommand.IsImmutableSqlConstant(constant.Value))
                    _scanFlags |= RawScanFlags.UnsupportedConstant;
                Add(RawShapeTokenKind.Constant, constant.Value);
                return true;

            case DefaultExpression:
                // The comparer adds no members for a default expression.
                return true;

            case GotoExpression @goto:
                AddEnum(@goto.Kind);
                AddReference(@goto.Target);
                return WriteExpression(@goto.Value);

            case IndexExpression index:
                ObserveValueNode(index);
                CheckRowDependentLookup(index);
                AddSymbolOrNull(index.Indexer);
                var indexWritten = WriteExpression(index.Object);
                indexWritten &= WriteArguments(index);
                return indexWritten;

            case InvocationExpression invocation:
                return WriteExpression(invocation.Expression)
                    && WriteArguments(invocation);

            case LabelExpression label:
                AddReference(label.Target);
                return WriteExpression(label.DefaultValue);

            case LambdaExpression lambda:
                return WriteLambda(lambda);

            case ListInitExpression listInit:
                return WriteExpression(listInit.NewExpression)
                    && WriteInitializers(listInit.Initializers);

            case LoopExpression loop:
                AddReference(loop.BreakLabel);
                AddReference(loop.ContinueLabel);
                return WriteExpression(loop.Body);

            case MemberExpression member:
                // The raw recipe cannot describe a captured command that changes the statement by
                // itself; the prepared IR serialises the command instead (see the constant-receiver
                // branch below).
                if (_collect && typeof(QueryCommand).IsAssignableFrom(member.Type))
                    _scanFlags |= RawScanFlags.CapturedCommand;

                AddSymbolOrNull(member.Member);
                // ExpressionPlanEqualityComparer.CompareMember: when the receiver is a constant (a
                // compiler closure), only its declared type is compared. The closure instance itself is
                // carried by the descriptor's closure identities, never by the expression token.
                if (member.Expression is ConstantExpression receiver)
                {
                    AddOwnerType(receiver.Type);

                    // The legacy hash resolves a captured command member and folds its plan hash into
                    // the bucket, so the effective partition is the command's own structure. The IR
                    // writes that structure into the stream: the stored key no longer retains the
                    // closure, and equality no longer depends on a hash collision.
                    if (_preparedStream && typeof(QueryCommand).IsAssignableFrom(member.Type))
                    {
                        var captured = ExpressionPlanEqualityComparer.ResolveCapturedCommand(
                            receiver.Type, member.Member, receiver.Value, out _);
                        // A nested command that a non-lowered clause (join condition, grouping,
                        // window, ...) still carries as a closure value must obtain its IR before
                        // the parent stream can complete and before any plan lookup or execution.
                        if (_buildingAnalysis && !captured.IsPrepared)
                            captured.PrepareCommand(false, CancellationToken.None);
                        // A nested command's own clauses are not nodes of the armed root: keep
                        // its stream out of the outer value-shape collector (its preparation
                        // observes it on its own writer).
                        var suppressed = SuppressValueObservation();
                        try
                        {
                            return QueryCommand.PreparedShape.WriteCommand(this, captured, includeCtes: true, depth: 0);
                        }
                        finally
                        {
                            RestoreValueObservation(suppressed);
                        }
                    }

                    if (_collect || _recordCaptures || _recordHandles)
                        RecordCapture(receiver, member);
                    return true;
                }

                // The capture path is the chain of member reads that ends at the constant receiver.
                if ((_collect || _recordCaptures || _recordHandles) && member.Expression is MemberExpression)
                {
                    _chain.Add(member);
                    try
                    {
                        return WriteExpression(member.Expression);
                    }
                    finally
                    {
                        _chain.RemoveAt(_chain.Count - 1);
                    }
                }

                return WriteExpression(member.Expression);

            case MemberInitExpression memberInit:
                return WriteExpression(memberInit.NewExpression)
                    && WriteBindings(memberInit.Bindings);

            case MethodCallExpression call:
                var computedCall = ComputedInstructionIndex;
                ObserveValueNode(call);
                CheckCallGates(call);
                AddSymbolOrNull(call.Method);
                var callWritten = WriteExpression(call.Object);
                callWritten &= WriteArguments(call);
                if (callWritten)
                    RecordComputedSource(computedCall, call);
                return callWritten;

            case NewArrayExpression newArray:
                return WriteExpressionList(newArray.Expressions);

            case NewExpression @new:
                var computedNew = ComputedInstructionIndex;
                AddSymbolOrNull(@new.Constructor);
                var newWritten = WriteArguments(@new)
                    && WriteMemberList(@new.Members);
                if (newWritten)
                    RecordComputedSource(computedNew, @new);
                return newWritten;

            case ParameterExpression parameter:
                var ordinal = _buildingAnalysis ? NavigationAliasOrdinal(parameter) : -1;
                var lambdaParameterId = _buildingAnalysis ? FindActiveLambdaParameterId(parameter) : -1;
                if (_buildingAnalysis && _packedKinds is { } packedKinds && lambdaParameterId >= 0)
                    (LambdaReferences ??= [])[packedKinds.Count - 1] = lambdaParameterId;
                if (ordinal >= 0)
                    Add(RawShapeTokenKind.NavigationParameter, parameter.Type, ordinal);
                else
                    Add(RawShapeTokenKind.Parameter, parameter.Type);
                return true;

            case RuntimeVariablesExpression runtimeVariables:
                return WriteExpressionList(runtimeVariables.Variables);

            case SwitchExpression @switch:
                AddSymbolOrNull(@switch.Comparison);
                return WriteExpression(@switch.SwitchValue)
                    && WriteCaseBranch(@switch.DefaultBody)
                    && WriteSwitchCases(@switch.Cases);

            case TryExpression @try:
                return WriteExpression(@try.Body)
                    && WriteExpression(@try.Fault)
                    && WriteExpression(@try.Finally)
                    && WriteCatchBlocks(@try.Handlers);

            case TypeBinaryExpression typeBinary:
                AddType(typeBinary.TypeOperand);
                return WriteExpression(typeBinary.Expression);

            case UnaryExpression unary:
                WriteOperator(unary.Method, unary.IsLifted, unary.IsLiftedToNull, false);
                return WriteExpression(unary.Operand);

            default:
                if (node.NodeType == ExpressionType.Extension)
                {
                    // The comparer falls back to the extension's own Equals; a published recipe must
                    // not own an arbitrary extension payload, and the renderer has no SQL form for it.
                    if (_collect)
                        _scanFlags |= RawScanFlags.UnsupportedConstant;
                    else if (_gateScan)
                        _scanFlags |= RawScanFlags.OpaqueExtension;
                    AddObject(node);
                    return true;
                }

                return false;
        }
    }

    /// <summary>
    /// Records one captured receiver: its identity token (the bucket partition), the live handle
    /// (invocation binding), and — on publication — the member path from the closure to the value.
    /// </summary>
    private void RecordCapture(ConstantExpression receiver, MemberExpression innermost)
    {
        if (_collect)
            _closures.Add(_keyByReceiverType ? receiver.Value?.GetType() : PlanObjectIdentity.For(receiver.Value));

        // The prepared probe needs the live receiver but not the identity token: the prepared key
        // compares the receiver by declared type, and the invocation binder reads the current value.
        if (_collect || _recordHandles)
            _handles.Add(receiver.Value);

        if (!_recordCaptures)
            return;

        if (_buildingAnalysis)
            SlotSources.Add(_chain.Count > 0 ? _chain[0] : innermost);

        // The outermost member is the parameter source; the path is applied from the closure down.
        var path = new MemberInfo[_chain.Count + 1];
        path[0] = innermost.Member;
        for (var i = 0; i < _chain.Count; i++)
            path[i + 1] = _chain[_chain.Count - 1 - i].Member;

        var name = _chain.Count > 0 ? _chain[0].Member.Name : innermost.Member.Name;
        var valueType = _chain.Count > 0 ? _chain[0].Type : innermost.Type;
        _captures.Add(new ShapeCapture(receiver.Type, valueType, path, name));
    }

    /// <summary>
    /// The raw-recipe gates of a method call: unkeyed SQL shapes, IN/value-list forms and a
    /// row-dependent dictionary/index lookup.
    /// </summary>
    private void CheckCallGates(MethodCallExpression call)
    {
        if (!_collect)
            return;

        if (SqlShapeDependency.IsUnkeyed(call))
        {
            _scanFlags |= RawScanFlags.UnkeyedSqlShape;
            return;
        }

        if ((_scanFlags & RawScanFlags.UnpublishableValueList) != 0)
            return;

        if (_field == RawExpressionField.Condition && InValues.IsAnyValueListSource(call))
            _scanFlags |= RawScanFlags.UnpublishableValueList;
        else if ((_field == RawExpressionField.Projection || _field == RawExpressionField.Group)
            && InValues.IsUnkeyedValueListSource(call))
            _scanFlags |= RawScanFlags.UnpublishableValueList;
        else if (call.Method.Name == "get_Item")
            CheckRowDependentLookup(call);
    }

    private void CheckRowDependentLookup(Expression node)
    {
        if (_collect
            && (_scanFlags & RawScanFlags.UnpublishableValueList) == 0
            && DictionaryLookup.TryGetLookup(node, out _, out var key)
            && key.Has<ParameterExpression>())
        {
            _scanFlags |= RawScanFlags.UnpublishableValueList;
        }
    }

    // Built-in operators normally need only the flags; overloads retain the exact method.
    private void WriteOperator(MethodInfo? method, bool lifted, bool liftedToNull, bool hasConversion)
    {
        AddInt((lifted ? 1 : 0) | (liftedToNull ? 2 : 0)
            | (method is not null ? 4 : 0) | (hasConversion ? 8 : 0));
        if (method is not null)
            Add(RawShapeTokenKind.Symbol, method);
    }

    private bool WriteLambda(LambdaExpression lambda)
    {
        // Structural probe only (_keyByReceiverType, raw materialize): avoid lambda.Parameters for a
        // one-parameter lambda. Tokens, reuse rejection and the parameter stack are unchanged.
        var lambdaInstruction = _buildingAnalysis && _packedKinds is { } packedKinds ? packedKinds.Count - 1 : -1;
        var single = _keyByReceiverType && !_preparedStream && _packedKinds is null && _packedExpected is null
            && lambda.Body is not ParameterExpression ? LambdaParameterReader.Single(lambda) : null;
        var parameters = single is not null ? null : lambda.Parameters;
        var count = single is not null ? 1 : parameters!.Count;
        var start = _parameters.Count;
        var lambdaParameterCount = 0;
        for (var i = 0; i < count; i++)
        {
            var parameter = single ?? parameters![i];
            for (var j = 0; j < _parameters.Count; j++)
            {
                if (ReferenceEquals(_parameters[j], parameter))
                    return false;
            }

            _parameters.Add(parameter);
        }

        if (parameters is not null && lambdaInstruction >= 0)
            lambdaParameterCount = BeginLambdaParameters(lambdaInstruction, parameters);
        try
        {
            AddCount(count);
            for (var i = 0; i < count; i++)
                Add(RawShapeTokenKind.Parameter, (single ?? parameters![i]).Type);

            return WriteExpression(lambda.Body);
        }
        finally
        {
            EndLambdaParameters(lambdaParameterCount);
            _parameters.RemoveRange(start, count);
        }
    }

    /// <summary>
    /// Writes an indexed argument list (method call, invocation, index, constructor or element
    /// initializer arguments) in the same token order as <see cref="WriteExpressionList"/>: the
    /// count first, then each argument. Reading through <see cref="IArgumentProvider"/> avoids the
    /// ListArgumentProvider-backed ReadOnlyCollection that the Arguments properties materialise on
    /// their first read of a fresh node.
    /// </summary>
    private bool WriteArguments(IArgumentProvider arguments)
    {
        var count = arguments.ArgumentCount;
        AddCount(count);
        // No short-circuit: later arguments keep their observer positions after an unsupported one.
        var written = true;
        for (var i = 0; i < count; i++)
            written &= WriteExpression(arguments.GetArgument(i));

        return written;
    }

    private bool WriteExpressionList(IReadOnlyList<Expression>? expressions)
    {
        if (expressions is null)
        {
            AddNull();
            return true;
        }

        AddCount(expressions.Count);
        var written = true;
        for (var i = 0; i < expressions.Count; i++)
            written &= WriteExpression(expressions[i]);

        return written;
    }

    private bool WriteMemberList(IReadOnlyList<MemberInfo>? members)
    {
        if (members is null)
        {
            AddNull();
            return true;
        }

        AddCount(members.Count);
        for (var i = 0; i < members.Count; i++)
            AddSymbolOrNull(members[i]);

        return true;
    }

    private bool WriteInitializers(IReadOnlyList<ElementInit>? initializers)
    {
        if (initializers is null)
        {
            AddNull();
            return true;
        }

        AddCount(initializers.Count);
        for (var i = 0; i < initializers.Count; i++)
        {
            var initializer = initializers[i];
            AddSymbolOrNull(initializer.AddMethod);
            if (!WriteArguments(initializer))
                return false;
        }

        return true;
    }

    private bool WriteBindings(IReadOnlyList<MemberBinding>? bindings)
    {
        if (bindings is null)
        {
            AddNull();
            return true;
        }

        AddCount(bindings.Count);
        for (var i = 0; i < bindings.Count; i++)
        {
            var binding = bindings[i];
            AddEnum(binding.BindingType);
            AddSymbolOrNull(binding.Member);

            switch (binding)
            {
                case MemberAssignment assignment:
                    if (!WriteExpression(assignment.Expression))
                        return false;
                    break;

                case MemberListBinding listBinding:
                    if (!WriteInitializers(listBinding.Initializers))
                        return false;
                    break;

                case MemberMemberBinding memberBinding:
                    if (!WriteBindings(memberBinding.Bindings))
                        return false;
                    break;

                default:
                    return false;
            }
        }

        return true;
    }

    private bool WriteSwitchCases(IReadOnlyList<SwitchCase>? cases)
    {
        if (cases is null)
        {
            AddNull();
            return true;
        }

        AddCount(cases.Count);
        for (var i = 0; i < cases.Count; i++)
        {
            var @case = cases[i];
            if (!WriteCaseBranch(@case.Body)
                || !WriteExpressionList(@case.TestValues))
                return false;
        }

        return true;
    }

    private bool WriteCatchBlocks(IReadOnlyList<CatchBlock>? handlers)
    {
        if (handlers is null)
        {
            AddNull();
            return true;
        }

        AddCount(handlers.Count);
        for (var i = 0; i < handlers.Count; i++)
        {
            var handler = handlers[i];
            if (!WriteExpression(handler.Body)
                || !WriteExpression(handler.Variable)
                || !WriteExpression(handler.Filter))
                return false;

            AddType(handler.Test);
        }

        return true;
    }
}
