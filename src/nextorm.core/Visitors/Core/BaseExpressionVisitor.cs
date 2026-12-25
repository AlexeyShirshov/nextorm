using System.Collections;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.ObjectPool;

namespace NextORM.Core;
/// <summary>
/// Base class for the expression visitors: holds the dialect, column/alias/parameter providers,
/// parameter list and logging state shared by the derived visitors.
/// </summary>
public class BaseExpressionVisitor : ExpressionVisitor, ICloneable, IDisposable
{
    private readonly Type _entityType;
    private readonly ISqlDialect _dialect;
    private readonly IColumnsProvider _columnsProvider;
    private readonly int _dim;
    /// <summary>The SQL builder the visitor renders into, or <c>null</c> in parameter-only mode.</summary>
    protected readonly StringBuilder? _builder;
    private readonly ObjectPool<StringBuilder> _sbPool;
    private readonly List<Parameter> _params;
    private readonly ILogger? _logger;
    private bool _needAliasForColumn;
    private string? _colName;
    private readonly IAliasProvider? _aliasProvider;
    private readonly IParameterProvider _parameterProvider;
    private readonly IQueryRegistry _queryProvider;
    private readonly bool _dontNeedAlias;
    /// <summary>
    /// Whether the visitor only collects parameters and does not append SQL (parameter-only mode).
    /// </summary>
    protected readonly bool _paramMode;
    private bool _disposedValue;
    private readonly VisitorOptions _options;
    private readonly SqlParameterTemplateCapture? _capture;
    private SqlParameterTemplateRecorder? _recorder;
    private List<SqlParameterTrackedFragment>? _tracked;
    private List<BaseExpressionVisitor>? _adopted;
    private string? _renderedText;
    private bool _flattened;

    /// <summary>
    /// Creates a visitor from a single <see cref="VisitorOptions"/> value.
    /// </summary>
    public BaseExpressionVisitor(VisitorOptions options)
    {
        _options = options;
        _entityType = options.EntityType;
        _dialect = options.Dialect;
        _columnsProvider = options.ColumnsProvider;
        _dim = options.Dim;
        _aliasProvider = options.AliasProvider;
        _parameterProvider = options.ParameterProvider;
        _queryProvider = options.QueryProvider;
        _dontNeedAlias = options.DontNeedAlias;
        _paramMode = options.ParamMode;
        _sbPool = options.SbPool ?? StringBuilderPool.Shared;
        _builder = options.ParamMode ? null : _sbPool.Get();
        _params = options.Params;
        _logger = options.Logger;
        _capture = options.Capture;
    }

    /// <summary>
    /// Whether the column currently being rendered needs an alias, for example because it is cast or
    /// repeated.
    /// </summary>
    public bool NeedAliasForColumn { get => _needAliasForColumn; internal set => _needAliasForColumn = value; }
    /// <summary>The provider that resolves the columns and table aliases of the query sources.</summary>
    public IColumnsProvider SourceProvider => _columnsProvider;
    /// <summary>The name of the column currently being rendered, if any.</summary>
    public string? ColumnName { get => _colName; internal set => _colName = value; }
    /// <summary>
    /// The identifier a derived or CTE source exposes for the column currently being rendered, when the
    /// reference was rendered from that source's declared output name instead of a physical column. A
    /// typed CTE declaration body must alias such a column to its projection member name, because the
    /// body's output names are what the outer chain resolves (#350). Unlike
    /// <see cref="ColumnName"/> it is a declaration-only signal and does not affect a final select list,
    /// where the physical-column bookkeeping keeps its existing alias behaviour.
    /// <para>
    /// Scope is **one select-list entry**, because <c>SqlSourceRenderer.MakeColumn</c> builds a fresh
    /// visitor per entry (<c>SqlBuildContext.CreateColumnVisitor</c> always constructs a new one) and the
    /// signal is read in the same call that renders the column. It is therefore never carried into the
    /// next column — pinned by
    /// <c>T363NamedDtoCteAliasTests.Mixed_body_should_alias_the_renamed_derived_column_only</c>. If
    /// visitors are ever pooled, this member must be reset with <see cref="ColumnName"/>.
    /// </para>
    /// </summary>
    internal string? DerivedColumnName { get; set; }
    /// <summary>
    /// Which column of a <see cref="Range{T}"/> pair is currently being rendered, so a
    /// <see cref="RangeColumnsAttribute"/> member is emitted as its lower or upper physical column
    /// rather than as a single column. <see cref="RangeColumnRole.None"/> outside a pair projection.
    /// </summary>
    internal RangeColumnRole RangeColumnRole { get; set; }
    /// <summary>
    /// The storage unit of the duration column currently being rendered on a provider without a native
    /// duration type, or <c>null</c> for a native/absent duration. A <see cref="TimeSpan"/> value that is
    /// folded into a parameter while this is set is converted to the unit, so a comparison against a
    /// duration column keeps matching the stored integer form.
    /// </summary>
    internal DurationUnit? DurationUnitContext { get; set; }

    /// <summary>
    /// The value converter of the mapped column currently being compared, or <c>null</c>. A constant
    /// or captured value that is folded into a parameter while this is set is converted to the column's
    /// provider representation (the same <see cref="IPropertyValueConverter.ConvertToProvider"/> the
    /// write seam uses), so a comparison against a converted column binds the converted value.
    /// </summary>
    internal MemberTranslator.ResolvedConverter? ConverterContext { get; set; }

    /// <summary>
    /// When set, a mapped column's declared collation (see <see cref="CollationAttribute"/>) is not
    /// applied while the expression is rendered. Used by operators that impose their own collation
    /// (ordinal comparison, the explicit <c>collate</c> function), so the column's collation is not
    /// emitted twice.
    /// </summary>
    internal bool SuppressColumnCollation { get; set; }

    /// <summary>
    /// Whether the expression currently being rendered is the direct operand of a comparison. Providers
    /// whose row constructor is a flat tuple (MySQL/MariaDB/SQLite, <see cref="ITupleRenderer.RenderElement"/>
    /// is <see langword="null"/>) may emit it only in that position inside a predicate clause; the flag is
    /// scoped to a single <see cref="VisitComparisonOperand"/> call, and <see cref="Clone"/> does not copy
    /// it, so a function argument rendered through a clone cannot inherit the permission.
    /// </summary>
    internal bool IsDirectTupleComparisonOperand { get; set; }

    /// <summary>
    /// Converts a <see cref="TimeSpan"/> parameter value to the storage unit of the duration column
    /// currently being rendered; every other value passes through.
    /// </summary>
    internal object? NormalizeDurationValue(object? value)
        => value is TimeSpan duration && DurationUnitContext is { } unit
            ? DurationStorage.ToStorage(duration, unit)
            : value;

    /// <summary>
    /// Converts a value folded into a parameter through the compared column's converter (when
    /// <see cref="ConverterContext"/> is set) and otherwise through the duration storage unit. A SQL
    /// <c>NULL</c> follows the converter's <see cref="IPropertyValueConverter.ConvertsNulls"/> policy.
    /// A comparison over an enum is lowered by the compiler to its integer underlying type, so a folded
    /// underlying value is first coerced back to the enum model.
    /// </summary>
    internal object? NormalizeParameterValue(object? value)
    {
        // The converter path shares its ConvertsNulls policy with the value-list translator through
        // ConvertToProviderValue, so the null handling has a single implementation.
        if (ConverterContext is { } scope)
            return ConvertToProviderValue(scope.Converter, CoerceToModel(value, scope.ModelType));

        return NormalizeDurationValue(value);
    }

    /// <summary>
    /// Converts a value to the provider representation of an explicit <paramref name="converter"/>,
    /// honouring its <see cref="IPropertyValueConverter.ConvertsNulls"/> policy. Shared by the
    /// value-list translator, whose elements are already model-typed.
    /// </summary>
    internal static object? ConvertToProviderValue(IPropertyValueConverter? converter, object? value)
    {
        if (converter is null)
            return value;

        if (value is null && !converter.ConvertsNulls)
            return null;

        return converter.ConvertToProvider(value);
    }

    private static object? CoerceToModel(object? value, Type modelType)
    {
        if (value is null)
            return null;

        if (modelType.IsEnum && !value.GetType().IsEnum)
            return Enum.ToObject(modelType, value);

        return value;
    }

    private static bool IsConvertibleConstant(Type constantType, Type modelType)
    {
        var constant = Nullable.GetUnderlyingType(constantType) ?? constantType;
        return constant == modelType
            || (modelType.IsEnum && constant == Enum.GetUnderlyingType(modelType));
    }

    /// <summary>
    /// Renders one operand of a comparison whose opposite operand is a value-converted column. The
    /// operand is converted through the column's converter only when it is a value expression (a
    /// constant, a captured local or a foldable call); an operand that references a query column keeps
    /// its normal rendering, so a nested arithmetic expression such as <c>x.State == x.Id + 1</c> is
    /// not converted.
    /// </summary>
    /// <param name="operand">The operand to render.</param>
    /// <param name="converter">The converter of the opposite operand, or <c>null</c>.</param>
    internal void VisitComparisonOperand(Expression operand, MemberTranslator.ResolvedConverter? converter)
    {
        // A tuple that is not an inline constructor (a captured local, a parameter or a tuple-typed
        // member) has no flat-provider SQL form; reject it before it folds to a single Tuple parameter.
        TupleSqlTranslator.ValidateComparisonOperand(this, operand);

        // Scope the flat-row-constructor permission to this one comparison operand: only a direct tuple
        // constructor (possibly under a Convert) is granted it, and the flag is restored before the
        // opposite operand is rendered. A function argument is rendered through Clone(), which does not
        // copy the flag, so a constructor nested in a function call stays rejected.
        var previous = IsDirectTupleComparisonOperand;
        IsDirectTupleComparisonOperand = TupleSqlTranslator.IsDirectTupleConstructor(operand);
        try
        {
            VisitComparisonOperandCore(operand, converter);
        }
        finally
        {
            IsDirectTupleComparisonOperand = previous;
        }
    }

    private void VisitComparisonOperandCore(Expression operand, MemberTranslator.ResolvedConverter? converter)
    {
        if (converter is not { } scope)
        {
            Visit(operand);
            return;
        }

        // A column-referencing operand is ordinary SQL: its own constants must not be converted. The
        // exception is a CASE/SWITCH, which is still a value of the compared column: its branches are
        // converted while its test/selector is left alone (see the conditional/switch translator).
        // Has<T> walks the whole operand with a freshly allocated visitor, so the answer is computed
        // once for both decisions below.
        var hasParameter = operand.Has<ParameterExpression>();
        if (hasParameter && !IsConditionalValue(operand))
        {
            Visit(operand);
            return;
        }

        var previous = ConverterContext;
        ConverterContext = scope;
        try
        {
            // A compound parameter-free value (a + b, a ?? b, a ? b : c) is a single value: fold the
            // whole expression to one parameter so the converter runs once on the result. Visiting it
            // would convert each leaf on its own and bind raw arithmetic/concat over provider values
            // (e.g. a string converter: '001' + '002' instead of ConvertToProvider(3) == '003').
            if (!hasParameter && IsCompoundValue(operand))
                EmitFoldedParameter(operand);
            else
                Visit(operand);
        }
        finally
        {
            ConverterContext = previous;
        }
    }

    // Distinguishes a compound value expression from a single constant/captured value. A Convert
    // wrapper (the compiler's enum-comparison lowering) is transparent, so a compound operand under a
    // cast is still folded as a whole. C# lowers a string a + b to string.Concat(a, b), so that call is
    // compound too (the individual leaves must not be converted and concatenated in their provider form).
    internal static bool IsCompoundValue(Expression operand) => TypeFacts.UnwrapConvert(operand) switch
    {
        BinaryExpression => true,
        ConditionalExpression => true,
        SwitchExpression => true,
        UnaryExpression => true,
        MethodCallExpression { Object: null } call
            when call.Method.DeclaringType == typeof(string) && call.Method.Name == nameof(string.Concat) => true,
        _ => false,
    };

    // True for a conditional/switch expression (possibly under a Convert), whose branch values are
    // converted while its test/selector is not.
    private static bool IsConditionalValue(Expression operand)
        => TypeFacts.UnwrapConvert(operand) is ConditionalExpression or SwitchExpression;

    /// <summary>
    /// Evaluates a captured member through this render's <see cref="CapturedValueCache"/>, so every
    /// distinct captured member is read at most once per execution. Without a cache (parameter
    /// extraction, a raw override or a no-cache render) the existing accessor runs unchanged.
    /// </summary>
    /// <param name="node">The captured member access to evaluate.</param>
    internal object? EvaluateCaptured(MemberExpression node)
        => CapturedValueCache.Current is { } cache
            ? cache.GetOrEvaluate(node, _queryProvider, _logger)
            : ValueExpressionAccessor.Evaluate(node, _queryProvider, _logger);

    /// <summary>
    /// Registers a captured local (a closure member access) as a query parameter exactly once per
    /// rendered statement. A repeat occurrence of the same expression does not append a second
    /// <see cref="Parameter"/> (which would emit two identically named placeholders and leave one of
    /// them unbound); the caller still emits the placeholder so every occurrence shares the position.
    /// </summary>
    /// <param name="name">The placeholder name the caller emits.</param>
    /// <param name="value">The evaluated value of the captured local.</param>
    /// <param name="source">The captured member-access expression.</param>
    /// <param name="recordCaptureName">
    /// Whether the parameter records the capture-slot leaf name. Disabled for a bridge adapter whose
    /// value comes from a compiled owner accessor rather than from the member chain itself.
    /// </param>
    /// <returns>The registered parameter, or the existing one a repeated occurrence reuses.</returns>
    internal Parameter TryAddCapturedParameter(string name, object? value, Expression source, bool recordCaptureName = true)
    {
        // Layout-slot identity (issue #552): the slot descriptor of the captured source replaces
        // the former ExpressionKey identity, so de-duplication is a compile-time slot decision.
        var key = ParameterSlotKey.TryCreate(source);
        var normalized = NormalizeParameterValue(value);
        for (var i = 0; i < _params.Count; i++)
        {
            // The name is part of the identity: a batch renders several statements that share one
            // parameter list with a per-statement prefix, so the same captured source has to stay a
            // distinct parameter in each statement. The live value is part of it too: folded
            // operands (set operations) can carry equal slot descriptors rooted at
            // different closure instances, and merging those into the first occurrence's parameter
            // would bind the wrong holder's value to the later operand.
            if (_params[i].Name == name && _params[i].CapturedSlotKey is { } existing && key is { } slotKey && existing.Equals(slotKey)
                && Equals(_params[i].Value, normalized))
                return _params[i];
        }
        // Two distinct captures can share one leaf name (a parent local and a child subquery's
        // holder field both named "threshold"): they stay distinct parameters above (different
        // key/value), so the later name must be uniquified — two same-named DbParameters in one
        // command cannot be bound by name-based providers (Microsoft.Data.Sqlite refuses with
        // "Must add values for the following parameters"), and sharing one entry would bind the
        // wrong holder's value to the later occurrence. The suffix is a pure function of the
        // registration order in this list, so the param-collection and emission passes agree.
        var uniqueName = name;
        var suffix = 0;
        while (true)
        {
            var collides = false;
            for (var i = 0; i < _params.Count; i++)
            {
                if (_params[i].Name == uniqueName)
                {
                    collides = true;
                    break;
                }
            }

            if (!collides)
                break;

            suffix++;
            uniqueName = name + "_" + suffix;
        }

        var typeInfo = ParameterTypeContext;
        ParameterNormalization? normalization = ConverterContext is { } converterScope
            ? new ParameterNormalization(converterScope.Converter, converterScope.ModelType, null)
            : DurationUnitContext is { } durationUnit && value is TimeSpan
                ? new ParameterNormalization(null, null, durationUnit)
                : null;
        var captureName = recordCaptureName ? ValueListBinding.TryGetCaptureLeafName(source) : null;
        var parameter = new Parameter(uniqueName, normalized)
        {
            CapturedSlotKey = key,
            CaptureName = captureName,
            // A static member has no capture leaf name; an imported filter value may deliberately opt
            // out of the name mapping. Both still have a closure-free source the hit binder can read.
            Source = captureName is null ? ParameterSource.TryCreate(source) : null,
            Normalization = normalization,
            DbType = typeInfo?.DbType,
            Precision = typeInfo?.Precision,
            Scale = typeInfo?.Scale,
            // The guarded refresh recipe must not re-read the raw captured value when normalizing it
            // would not reproduce the bound value. A converter always counts (it may be value
            // dependent), a duration scope only when the value is a TimeSpan, and any remaining
            // normalization (enum coercion, duration storage) is caught by comparing the results.
            // The duration scope itself is set for every comparison on a dialect without a native
            // duration, so the scope alone is not a signal.
            HasConversion = ConverterContext is not null
                || (DurationUnitContext is not null && value is TimeSpan)
                || !Equals(normalized, value),
        };
        _params.Add(parameter);
        return parameter;
    }
    /// <summary>
    /// True when the built expression is used as a condition (WHERE/HAVING) instead of a value.
    /// </summary>
    protected virtual bool AsPredicate => false;

    // Internal collaboration surface for the visitor's translator classes (Visitors/*.cs).
    // Deliberately internal (and not protected) so the public/protected API of this type is
    // unchanged; it is not part of any provider-facing contract.
    internal ISqlDialect Dialect => _dialect;
    /// <summary>
    /// The statement-local SQL Server aggregate argument lift assigned only to a select-column visitor.
    /// It is deliberately not stored in <see cref="VisitorOptions"/> or propagated to nested visitors.
    /// </summary>
    internal SqlServerAggregateLift? AggregateLift { get; set; }
    internal IColumnsProvider ColumnsProvider => _columnsProvider;
    internal IAliasProvider? AliasProvider => _aliasProvider;
    internal IParameterProvider ParameterProvider => _parameterProvider;
    internal IQueryRegistry QueryProvider => _queryProvider;
    internal ObjectPool<StringBuilder> BuilderPool => _sbPool;
    internal List<Parameter> Params => _params;
    internal ILogger? Logger => _logger;
    internal Type EntityType => _entityType;
    internal int Dim => _dim;
    internal ParameterExpression? PrimaryJoinParameter { get; set; }
    internal bool ForceAlias { get; set; }
    internal bool DontNeedAlias => _dontNeedAlias && !ForceAlias;
    internal bool IncludeNestedSources => _options.IncludeNestedSources;
    internal bool IsParamMode => _paramMode;
    internal StringBuilder? Builder => _builder;
    /// <summary>The render-local capture of planner-owned parameter occurrences, or <see langword="null"/>.</summary>
    internal SqlParameterTemplateCapture? Capture => _capture;

    private Dictionary<Expression, Queue<object?>>? _windowFallbackValues;

    internal void RememberWindowFallbackValue(Expression source, object? value)
    {
        var pending = _windowFallbackValues ??= new(ReferenceEqualityComparer.Instance);
        if (!pending.TryGetValue(source, out var values))
            pending.Add(source, values = new Queue<object?>());
        values.Enqueue(value);
    }

    internal bool TryTakeWindowFallbackValue(Expression source, out object? value)
    {
        value = null;
        if (_windowFallbackValues is not { } pending || !pending.TryGetValue(source, out var values))
            return false;
        value = values.Dequeue();
        if (values.Count == 0)
            pending.Remove(source);
        return true;
    }
    /// <summary>
    /// The lowering of the mutation statement this visitor renders a fragment of, or <see langword="null"/>
    /// when the visitor is not part of a mutation render (D4g).
    /// </summary>
    internal MutationParameterLowering? MutationLowering => _options.MutationLowering;
    /// <summary>
    /// The recorder of this visitor's own builder, created on first use. Occurrences are recorded
    /// fragment-relative and relocated into the enclosing fragment when this visitor's text is written.
    /// </summary>
    internal SqlParameterTemplateRecorder? Recorder => _capture is null ? null : _recorder ??= new SqlParameterTemplateRecorder();

    /// <summary>
    /// The single funnel for a placeholder emitted into this visitor's builder: appends the placeholder
    /// exactly as before and records its occurrence. In parameter-extraction mode nothing is emitted and
    /// no occurrence is recorded, so the collected parameter list stays identical between the two passes.
    /// </summary>
    internal void EmitParameter(Parameter parameter, SqlStringLiteralRole role = SqlStringLiteralRole.Value)
    {
        if (_paramMode)
            return;

        SqlParameterEmission.Append(_builder!, Recorder, _dialect, _paramMode, _params, parameter, role, MutationLowering);
    }

    /// <summary>
    /// The single funnel for a placeholder appended into an arbitrary (local) builder and recorded by
    /// <paramref name="recorder"/>.
    /// </summary>
    internal void EmitParameter(
        StringBuilder builder,
        SqlParameterTemplateRecorder? recorder,
        Parameter parameter,
        SqlStringLiteralRole role = SqlStringLiteralRole.Value)
        => SqlParameterEmission.Append(builder, recorder, _dialect, _paramMode, _params, parameter, role, MutationLowering);

    /// <summary>
    /// Registers a placeholder whose text is embedded in a larger composed expression and records it as a
    /// one-occurrence fragment of this visitor's builder. Returns <see langword="null"/> in parameter mode.
    /// </summary>
    internal string? EmitParameterPlaceholder(Parameter parameter, SqlStringLiteralRole role = SqlStringLiteralRole.Value)
    {
        if (_paramMode)
            return null;

        var fragment = new SqlParameterTemplateRecorder();
        var placeholder = SqlParameterEmission.Create(fragment, _dialect, _paramMode, _params, parameter, role);
        if (placeholder is not null)
            TrackFragment(placeholder, fragment);
        return placeholder;
    }

    /// <summary>Tracks a child fragment that will appear verbatim in this visitor's builder.</summary>
    internal void TrackFragment(string text, SqlParameterTemplateRecorder? fragment)
    {
        if (_capture is not null && fragment is { OccurrenceCount: > 0 })
            (_tracked ??= []).Add(new SqlParameterTrackedFragment(text, null, fragment));
    }

    /// <summary>Appends a rendered fragment (looked up by string identity) to this visitor's builder.</summary>
    internal void AppendSql(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        if (_capture is not null && _capture.TryGetFragment(sql, out var fragment) && fragment.OccurrenceCount > 0)
            (_tracked ??= []).Add(new SqlParameterTrackedFragment(sql, null, fragment));

        _builder!.Append(sql);
    }

    /// <summary>Appends a fragment whose recorder is already known to this visitor's builder.</summary>
    internal void AppendOwnFragment(string text, SqlParameterTemplateRecorder? fragment)
    {
        TrackFragment(text, fragment);
        _builder!.Append(text);
    }

    /// <summary>
    /// Appends transformed text that embeds <paramref name="fragmentText"/> unchanged (a dialect wrapper
    /// such as <c>MakeCase</c>) and tracks the child occurrences at their offset inside the wrapper. When
    /// <paramref name="fragment"/> is omitted, the child's recorder is looked up by string identity in the
    /// capture (the renderer registers every statement it renders).
    /// </summary>
    internal void AppendTransformed(string appendedText, string fragmentText, SqlParameterTemplateRecorder? fragment = null)
    {
        if (_capture is not null)
        {
            fragment ??= _capture.TryGetFragment(fragmentText, out var tracked) ? tracked : null;
            if (fragment is { OccurrenceCount: > 0 })
                (_tracked ??= []).Add(new SqlParameterTrackedFragment(appendedText, fragmentText, fragment));
        }

        _builder!.Append(appendedText);
    }

    /// <summary>
    /// Appends a fragment at the end of an arbitrary target builder, merging its occurrences immediately.
    /// </summary>
    internal void AppendAtEnd(
        StringBuilder target,
        SqlParameterTemplateRecorder? targetRecorder,
        string text,
        SqlParameterTemplateRecorder? fragment = null)
    {
        fragment ??= _capture is not null && _capture.TryGetFragment(text, out var tracked) ? tracked : null;
        SqlParameterFragmentRelocation.AppendAtEnd(target, targetRecorder, text, fragment);
    }

    /// <summary>Adopts a child visitor whose rendered text this visitor embeds.</summary>
    internal void Adopt(BaseExpressionVisitor child)
    {
        if (_capture is not null)
            (_adopted ??= []).Add(child);
    }

    /// <summary>
    /// True when the builder currently renders a condition. A boolean SELECT projection assembles its
    /// expression in predicate context too: only the scalar boundary
    /// (<see cref="NextORM.Core.SqlSourceRenderer"/>'s <c>MakeBooleanPredicate(..., asPredicate: false)</c>)
    /// may legalise it, otherwise an inner AND/OR operand would become a bit scalar and T-SQL rejects
    /// <c>predicate and cast(case ... as bit)</c>.
    /// </summary>
    internal bool IsPredicateContext => AsPredicate || BooleanSelectProjection;
    /// <summary>
    /// True while a boolean expression is rendered as a <c>SELECT</c> list entry (the approved
    /// boolean projection position). The null-safe comparison/presence translation is enabled here
    /// just as it is in a predicate context, but the dialect scalar legalisation is applied once at
    /// the projection boundary instead of to the inner predicate nodes.
    /// </summary>
    internal bool BooleanSelectProjection { get; set; }
    /// <summary>
    /// True in the two approved positions of the #296 null-safe translation: a real predicate context
    /// (WHERE/HAVING, JOIN ON, an <c>Exists</c> body) and the approved boolean <c>SELECT</c>
    /// projection. Value positions (ORDER BY, GROUP BY, window clauses, LIMIT BY, SET) keep their
    /// previous translation.
    /// </summary>
    internal bool NullSafePredicateEnabled => AsPredicate || BooleanSelectProjection;
    /// <summary>
    /// The expression-derived provider type to record on the next captured parameter registered
    /// within this scope, or <see langword="null"/>. Scoped to one comparison operand, mirroring
    /// <see cref="ConverterContext"/>.
    /// </summary>
    internal ParameterTypeInfo? ParameterTypeContext { get; set; }
    internal VisitorOptions Options => _options;
    /// <summary>The letter case in which this visitor emits SQL keywords, inherited from its options.</summary>
    internal KeywordCase KeywordCase => _options.KeywordCase;
    /// <summary>Resolves a lower-case keyword fragment (keywords and separators only) to the configured <see cref="KeywordCase"/>.</summary>
    internal string Kw(string text) => SqlKeywords.Of(_options.KeywordCase, text);
    /// <summary>
    /// The higher-order array lambda parameters bound by this visitor (name to emit for a parameter),
    /// or <c>null</c>. Overridden by <see cref="HigherOrderLambdaVisitor"/> so a nested lambda can see
    /// the parameters of the enclosing one.
    /// </summary>
    internal virtual IReadOnlyDictionary<ParameterExpression, string>? LambdaParameters => null;

    /// <summary>
    /// Appends a physical column/table identifier, quoting it through the dialect when identifier
    /// quoting is enabled for this command.
    /// </summary>
    internal void AppendIdentifier(string name) => AppendIdentifier(name, _options.QuoteIdentifiers);

    /// <summary>
    /// Appends a physical identifier that is always quoted through the dialect, regardless of the
    /// command's <c>QuoteIdentifiers</c> option. Used only by the identifier APIs whose string argument
    /// is a raw name that must never reach the SQL text unquoted (<c>SqlFunctions.Column&lt;T&gt;</c> and
    /// the <c>PivotValues</c>/<c>UnpivotValues</c> markers); the legacy alias/CTE raw callers keep
    /// <see cref="AppendIdentifier(string)"/> and its option-gated behaviour.
    /// </summary>
    internal void AppendAlwaysQuotedIdentifier(string name) => AppendIdentifier(name, true);

    /// <summary>Appends an identifier, quoting it when <paramref name="alwaysQuote"/> is set or identifier quoting is on.</summary>
    private void AppendIdentifier(string name, bool alwaysQuote)
    {
        if (alwaysQuote)
            _builder!.Append(_dialect.QuoteIdentifier(name));
        else
            _builder!.Append(name);
    }
    /// <inheritdoc/>
    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        if (!_paramMode
            && node.Object is null
            && node.Method.DeclaringType == typeof(Convert)            && node.Arguments is [Expression convertArg]
            && TypeFacts.TryGetNumericConversion(convertArg.Type, node.Method.ReturnType, out var convertTarget))
        {
            // Convert.ToXxx is a method call rather than a Convert node, so without this the
            // conversion was silently dropped.
            _needAliasForColumn = true;

            _builder!.Append(Kw("cast("));
            Visit(convertArg);
            _builder!.Append(Kw(" as ")).Append(_dialect.MakeTypeName(convertTarget)).Append(')');

            return node;
        }

        if (TupleSqlTranslator.TryTranslateCreate(this, node))
            return node;

        if (NormSqlTranslator.TryTranslateColumnReference(this, node))
            return node;

        if (ScalarFunctionTranslator.TryTranslateBuiltIn(this, node))
            return node;

        if (ScalarFunctionTranslator.TryTranslateSqlFunction(this, node))
            return node;

        if (WindowFunctionTranslator.TryTranslate(this, node))
            return node;

        if (InValuesTranslator.TryTranslateCollectionContains(this, node))
            return node;

        if (DynamicColumnsStoreTranslator.TryTranslate(this, node))
            return node;

        if (DictionaryLookupTranslator.TryTranslate(this, node))
            return node;

        if (node.Object?.Type == typeof(TableAlias))
        {
            if (!_paramMode)
                EmitTableAliasColumn(node);

            return node;
        }
        else if (node.Object?.Type == typeof(TableColumn))
        {
            throw new NotSupportedException($"Calls on {nameof(TableColumn)} are not supported.");
        }
        else if (NormSqlTranslator.TryTranslate(this, node))
            return node;
        else if (node.Object?.Type.IsAssignableTo(typeof(QueryCommand)) ?? false)
        {

        }
        else if (node.Type == typeof(string))
        {
            if (node.Object is null && node.Method.Name == nameof(string.Concat))
            {
                ScalarFunctionTranslator.EmitStringConcat(this, node);
                return node;
            }

            throw new NotSupportedException($"The method {node.Method.Name} is not supported.");
        }
        else if (!node.Has<ParameterExpression>())
        {
            EmitFoldedParameter(node);
            return node;
        }
        else if (node.Object?.Type.IsAssignableFrom(typeof(QueryCommand)) ?? false)
        {
            throw new NotSupportedException($"Instance calls on {node.Object.Type.Name} are not supported.");
        }

        // A string/math/date method that was not recognised above must not silently produce no SQL:
        // when the call cannot be folded to a parameter (it depends on a column) it is a clear error.
        if (node.Has<ParameterExpression>()
            && (node.Method.DeclaringType == typeof(string)
                || node.Method.DeclaringType == typeof(Math)
                || node.Method.DeclaringType == typeof(DateTime)))
            throw new NotSupportedException($"The method {node.Method.DeclaringType.Name}.{node.Method.Name} is not supported.");

        // An indexer (get_Item) that reached this point is not a captured lookup (handled by
        // DictionaryLookupTranslator above) and must not fall through: base.VisitMethodCall would emit
        // the collection object as a parameter and silently drop the key.
        if (node.Object is not null && node.Method.Name == "get_Item")
            throw new NotSupportedException(
                "The indexer is supported only on a captured Dictionary/List/array indexed inside the query " +
                "(dict[key], list[column], arr[i]); server-side array or JSON element access has no portable SQL form.");

        return base.VisitMethodCall(node);
    }

    /// <summary>
    /// Renders the column selected by a <see cref="TableAlias"/> accessor call, prefixing it with the
    /// table alias when the query has aliased sources.
    /// </summary>
    private void EmitTableAliasColumn(MethodCallExpression node)
    {
        if (!TableAliasAccessors.IsAccessor(node.Method.Name))
            throw new NotSupportedException(node.Method.Name);

        if (_columnsProvider.HasAliases && !_dontNeedAlias)
            AppendColumnAlias(node.Object!);

        if (node.Arguments is [ConstantExpression constExp])
            AppendIdentifier(constExp.Value?.ToString() ?? string.Empty);
        else if (node.Arguments is [Expression exp] && !exp.Has<ParameterExpression>())
            // A captured column name (t[column]) evaluates to its string value at render time; the
            // plan-key scan marks the shape unkeyed for it (SqlShapeDependency), so the evaluated
            // name can never leak into a cached plan built for a different column.
            AppendIdentifier(CompileExpression(exp));
        else if (TableAliasAccessors.AllowsExpression(node.Method.Name) && node.Arguments is [Expression computedExp])
            AppendIdentifier(CompileExpression(computedExp));
        else
            throw new NotSupportedException(node.Method.Name);
    }

    /// <summary>
    /// Renders a mapped entity's column selected by name
    /// (<c>SqlFunctions.Column&lt;T&gt;(entity, "name")</c>), prefixing it with the table alias when
    /// the query has aliased sources. The entity argument must be a source parameter; anything else
    /// would silently render an unqualified or wrong identifier.
    /// </summary>
    internal void AppendColumnReference(Expression source, string columnName)
    {
        var unwrapped = TypeFacts.UnwrapConvert(source);
        var target = ResolveColumnSource(unwrapped)
            ?? throw new BuildSqlCommandException(
                $"SqlFunctions.Column requires an entity source parameter (got '{source}').");

        if (_columnsProvider.HasAliases && !_dontNeedAlias)
            AppendColumnAlias(unwrapped, target);

        // The name is a raw identifier: quote it through the provider regardless of the command's
        // QuoteIdentifiers option, so a name with punctuation never becomes SQL text (R237-04).
        AppendAlwaysQuotedIdentifier(columnName);
    }

    /// <summary>
    /// Appends the table alias of the source that carries a by-name column. A projection member
    /// (<c>p.Item1</c> or a generated alias such as <c>p.Buyer</c>) is resolved by its 1-based
    /// occurrence, so a type repeated in the projection picks the right table instead of the first one.
    /// </summary>
    private void AppendColumnAlias(Expression source)
    {
        var target = ResolveColumnSource(source);
        if (target is null)
            return;

        AppendColumnAlias(source, target);
    }

    private void AppendColumnAlias(Expression source, ParameterExpression target)
    {
        string? tableAliasForColumn;

        if (target.Type.IsAssignableTo(typeof(IProjection)) && source is MemberExpression member)
        {
            var position = ProjectionAliasCache.GetMemberPosition(member.Member);
            var paramIdx = ProjectionAliasCache.GetOccurrence(target.Type, position);
            tableAliasForColumn = AliasResolver.GetAliasFromParam(this, member.Type, paramIdx, false);
        }
        else
        {
            tableAliasForColumn = AliasResolver.GetAliasFromParam(this, target, false);
        }

        if (!string.IsNullOrEmpty(tableAliasForColumn))
            _builder!.Append(tableAliasForColumn).Append('.');
    }

    private static ParameterExpression? ResolveColumnSource(Expression source)
    {
        // A by-name column is nearly always reached through the lambda parameter directly (h) or a
        // projection member (p.Item2). Both shapes expose the parameter structurally, so the common
        // path avoids allocating the expression visitor.
        return source switch
        {
            ParameterExpression parameter => parameter,
            MemberExpression { Expression: ParameterExpression parameter } => parameter,
            _ => VisitForColumnSource(source)
        };
    }

    private static ParameterExpression? VisitForColumnSource(Expression source)
    {
        var v = new TypeExpressionVisitor<ParameterExpression>();
        v.Visit(source);
        return v.Has ? v.Target : null;
    }

    /// <summary>
    /// Folds an expression with no lambda parameters (a call or a value-type constructor such as
    /// <c>new DateTime(2014, 3, 20)</c>) into a constant and emits it as a query parameter, caching
    /// the compiled delegate by expression key.
    /// </summary>
    internal void EmitFoldedParameter(Expression node)
    {
        var value = ValueExpressionAccessor.Evaluate(node, _queryProvider, _logger);
        var stable = InValues.IsStableValueExpression(node);
        // A folded value can still depend on the invocation (a captured dictionary key, a context
        // property, a static member). Its source expression is rewritten closure-free on the miss and
        // re-evaluated from the probe's handles on a hit; a shape-stable value stays a fixed slot.
        var source = stable ? null : ParameterSource.TryCreate(node);
        EmitPreparedFoldedParameter(value, stable, source);
    }

    internal void EmitPreparedFoldedParameter(object? value, bool stable, ParameterSource? source)
    {
        var normalized = NormalizeParameterValue(value);
        var paramName = _parameterProvider.GetParamName();
        var normalization = ConverterContext is { } converterScope
            ? new ParameterNormalization(converterScope.Converter, converterScope.ModelType, null)
            : DurationUnitContext is { } durationUnit && value is TimeSpan
                ? new ParameterNormalization(null, null, durationUnit)
                : null;
        var p = new Parameter(paramName, normalized)
        {
            Stable = stable,
            Source = source,
            Normalization = normalization,
            HasConversion = !Equals(normalized, value),
        };
        _params.Add(p);

        EmitParameter(p);
    }

    /// <summary>
    /// Registers a constant string as a stable query parameter and returns its placeholder, or
    /// <see langword="null"/> in parameter-only mode (where no SQL is appended). The placeholder is
    /// registered in both modes so the parameter list stays identical between parameter collection
    /// and rendering. The SQLite FTS translator uses it so a constant value argument (a search query,
    /// a matchinfo format or a snippet/highlight marker) never becomes a raw SQL literal.
    /// </summary>
    internal string? EmitStableStringParameter(string value)
    {
        var paramName = _parameterProvider.GetParamName();
        var parameter = new Parameter(paramName, NormalizeParameterValue(value)) { Stable = true };
        _params.Add(parameter);
        return EmitParameterPlaceholder(parameter);
    }

    /// <summary>Compiles and evaluates a computed column expression to its string form (cached by expression key).</summary>
    private string CompileExpression(Expression exp)
        => (string)ValueExpressionAccessor.Evaluate(exp, _queryProvider, _logger)!;

    /// <summary>Renders <paramref name="expression"/> into a fresh pooled builder (never in parameter mode).</summary>
    internal string VisitToString(Expression expression)
    {
        using var visitor = Clone();
        visitor.Visit(expression);
        return visitor.ToString();
    }

    /// <summary>
    /// Renders <paramref name="expression"/> like <see cref="VisitToString"/> but with the declared
    /// column collation suppressed, for operators that impose their own collation.
    /// </summary>
    internal string VisitToStringSuppressingColumnCollation(Expression expression)
    {
        using var visitor = Clone();
        visitor.SuppressColumnCollation = true;
        visitor.Visit(expression);
        return visitor.ToString();
    }

    /// <inheritdoc/>
    protected override Expression VisitNew(NewExpression node)
    {
        // new string(char, int) repeats a single character; SQL has no char literal, so the character
        // must be a compile-time constant and is rendered as a one-character string.
        if (node.Type == typeof(string)
            && node.Constructor is { } constructor
            && constructor.GetParameters() is [var charParam, var countParam]
            && charParam.ParameterType == typeof(char)
            && countParam.ParameterType == typeof(int)
            && node.Arguments is [var charArg, var countArg])
        {
            if (!SqlLiteral.TryGetConstantString(charArg, out var character))
                throw new NotSupportedException("The new string(char, n) character must be a constant.");

            if (_paramMode)
            {
                Visit(charArg);
                Visit(countArg);
                return node;
            }

            _needAliasForColumn = true;
            _builder!.Append(_dialect.MakeRepeat(
                RenderStringLiteral(character),
                VisitToString(countArg)));
            return node;
        }

        if (TupleSqlTranslator.TryTranslateNew(this, node))
            return node;

        // A value-type constructor that does not reference the query (for example
        // new DateTime(2014, 3, 20)) is a constant. Falling through to base.VisitNew would visit the
        // constructor arguments and concatenate their literals into meaningless SQL ("2014320"), so
        // fold the whole expression into a parameter instead.
        if (node.Type.IsValueType && !node.Has<ParameterExpression>())
        {
            EmitFoldedParameter(node);
            return node;
        }

        // A row-dependent new DateTime(year, month, day) (for example new DateTime(2024, 1, x.Id % 2 + 1))
        // translates to the dialect's date-from-parts expression. Falling through to base.VisitNew would
        // render the type name and its arguments as SQL ("DateTime(...)"), which no provider accepts, so
        // any other row-dependent DateTime constructor shape is refused here instead.
        if (node.Type == typeof(DateTime) && node.Has<ParameterExpression>())
        {
            if (node.Arguments is [var yearArg, var monthArg, var dayArg]
                && node.Constructor?.GetParameters() is
                    [{ ParameterType: var yearType }, { ParameterType: var monthType }, { ParameterType: var dayType }]
                && yearType == typeof(int) && monthType == typeof(int) && dayType == typeof(int))
            {
                if (!_dialect.SupportsDateArithmetic)
                    throw new NotSupportedException(
                        "A row-dependent new DateTime(year, month, day) constructor is not supported by this provider: " +
                        "the dialect has no date-from-parts translation.");

                if (_paramMode)
                {
                    Visit(yearArg);
                    Visit(monthArg);
                    Visit(dayArg);
                    return node;
                }

                _needAliasForColumn = true;
                _builder!.Append(_dialect.MakeDateFromParts(
                    VisitToString(yearArg),
                    VisitToString(monthArg),
                    VisitToString(dayArg)));
                return node;
            }

            throw new NotSupportedException(
                "A row-dependent DateTime constructor is supported only in the new DateTime(year, month, day) form; " +
                "this constructor shape has no SQL translation.");
        }

        return base.VisitNew(node);
    }

    /// <inheritdoc/>
    protected override Expression VisitIndex(IndexExpression node)
    {
        if (DictionaryLookupTranslator.TryTranslate(this, node))
            return node;

        if (MemberTranslator.VisitIndex(this, node) is { } translated)
            return translated;

        throw new NotSupportedException(
            "An index expression is supported only on a captured Dictionary/List/array indexed inside the query " +
            "(dict[key], list[column], arr[i]); server-side array or JSON element access has no portable SQL form.");
    }

    /// <inheritdoc/>
    protected override Expression VisitConstant(ConstantExpression node)
    {
        // A constant compared with a value-converted column is bound as a parameter carrying the
        // provider representation, not inlined as its raw model/underlying value.
        if (ConverterContext is { } scope && IsConvertibleConstant(node.Type, scope.ModelType))
        {
            EmitFoldedParameter(node);
            return node;
        }

        if (!_paramMode)
            TryEmitValue(node.Type, node.Value);

        return node;
    }

    /// <summary>
    /// Renders <paramref name="value"/> as a SQL string literal through the dialect's resolved policy
    /// (see <see cref="SqlStringLiteralPolicies"/>). Used by emitters that distinguish a value from a
    /// grammar-required token or a pattern; for a dialect without a built-in policy the result is the
    /// historic apostrophe-doubling helper.
    /// </summary>
    internal string RenderStringLiteral(
        string value,
        SqlStringLiteralRole role = SqlStringLiteralRole.Value,
        SqlStringGrammar grammar = SqlStringGrammar.None) =>
        SqlStringLiteralPolicies.For(Dialect).Render(value, role, grammar);

    /// <summary>
    /// Appends a constant literal (null, string/GUID, or primitive) to the builder. Returns
    /// <see langword="false"/> for values the caller must handle itself (anything non-primitive).
    /// </summary>
    internal bool TryEmitValue(Type t, object? v)
    {
        if (v is null)
            _builder!.Append(Kw("null"));
        else if (t == typeof(string) || t == typeof(Guid) || t == typeof(char))
        {
            // An inline string/Guid/char value is emitted as a string literal through the dialect's
            // resolved string-literal policy: the value is quoted so `'` in it cannot terminate the
            // literal early (the old raw append produced three apostrophes instead of four), while
            // grammar and pattern sites keep their own spelling. A char is a one-character string in
            // SQL (there is no char literal), so it takes exactly the same policy — including NUL,
            // which PostgreSQL rejects and the other providers transport with their measured recipe.
            _builder!.Append(RenderStringLiteral(v.ToString()!));
        }
        else if (t.IsPrimitive || t == typeof(decimal) || t == typeof(bool?))
        {
            // A nullable bool constant boxes to the underlying non-nullable value, so it renders
            // through the same dialect bool spelling. Without this arm the constant would fall
            // through and emit nothing, leaving a truncated predicate such as `ok =  then`.
            if (t == typeof(bool) || t == typeof(bool?))
                _builder!.Append(_dialect.MakeBool((bool)v));
            else
                // SQL literals must not depend on the current culture (ru-RU would render 0.2
                // as 0,2, which changes the statement). decimal is not an IsPrimitive type, so it
                // has to be listed explicitly or its literal would be dropped from the SQL.
                _builder!.Append(Convert.ToString(v, CultureInfo.InvariantCulture));
        }
        else if (t == typeof(TimeSpan) && v is TimeSpan duration)
        {
            // A duration literal: on a provider without a native type it is the stored integer in the
            // current duration context; a native provider (or a context-free duration) binds it as a
            // parameter so the driver maps it to its native type.
            if (DurationUnitContext is { } unit)
                _builder!.Append(DurationStorage.ToStorage(duration, unit).ToString(CultureInfo.InvariantCulture));
            else
            {
                var paramName = _parameterProvider.GetParamName();
                // A TimeSpan literal is part of the expression shape: it cannot change between two
                // executions of a cached plan, so a hit may keep the miss-time value.
                var parameter = new Parameter(paramName, duration) { Stable = true };
                _params.Add(parameter);
                EmitParameter(parameter);
            }
        }
        else
            return false;

        return true;
    }
    /// <inheritdoc/>
    protected override Expression VisitMember(MemberExpression node)
        => MemberTranslator.VisitMember(this, node) ?? base.VisitMember(node);

    /// <inheritdoc/>
    protected override Expression VisitParameter(ParameterExpression node)
        => MemberTranslator.TryVisitScalarSourceParameter(this, node) ? node : base.VisitParameter(node);

    /// <inheritdoc/>
    /// <remarks>
    /// Only the body is visited. A projection lambda stored as a <see cref="SelectExpression.Expression"/>
    /// (the single-column scalar form, for example <c>From(scalarCte).Select(n =&gt; n + 1)</c>) denotes its
    /// body's value; the parameter list is not a separate SQL operand, so the default
    /// <see cref="ExpressionVisitor"/> walk would visit the parameter after the body and emit the source
    /// column a second time (<c>(n + 1)n</c>). Higher-order array/JSON lambdas are extracted and walked by
    /// their own translators, so they do not rely on this method visiting a parameter list.
    /// </remarks>
    protected override Expression VisitLambda<T>(Expression<T> node)
    {
        Visit(node.Body);
        return node;
    }

    /// <inheritdoc/>
    protected override Expression VisitUnary(UnaryExpression node)
        => PredicateTranslator.VisitUnary(this, node) ?? base.VisitUnary(node);

    /// <summary>
    /// Renders a whole condition (WHERE/HAVING/JOIN ON) into this visitor's builder. A condition
    /// that is a bare boolean value is turned into a predicate by the dialect.
    /// </summary>
    internal void VisitCondition(Expression condition) => PredicateTranslator.VisitCondition(this, condition);
    /// <inheritdoc/>
    protected override Expression VisitConditional(ConditionalExpression node) => PredicateTranslator.VisitConditional(this, node);
    /// <inheritdoc/>
    protected override Expression VisitSwitch(SwitchExpression node) => PredicateTranslator.VisitSwitch(this, node);
    /// <inheritdoc/>
    protected override Expression VisitBinary(BinaryExpression node)
    {
        if (node.NodeType == ExpressionType.ArrayIndex && DictionaryLookupTranslator.TryTranslate(this, node))
            return node;

        return PredicateTranslator.VisitBinary(this, node);
    }
    /// <inheritdoc />
    /// <remarks>
    /// A type test has no representable SQL form: the engine has no discriminator and no runtime type
    /// switch, so the default <see cref="ExpressionVisitor"/> walk would silently render the bare
    /// operand as the condition and return wrong rows (#295). The rejection is unconditional and
    /// precedes any traversal of <c>node.Expression</c>, for both <c>TypeIs</c> and <c>TypeEqual</c>.
    /// </remarks>
    /// <exception cref="NotSupportedException">Always: a type-test expression cannot be translated to SQL.</exception>
    protected override Expression VisitTypeBinary(TypeBinaryExpression node)
        => throw new NotSupportedException("SQL translation of type-test expressions (TypeIs/TypeEqual) is not supported. Use explicit mapped-column predicates instead.");
    /// <summary>
    /// Renders an invocation expression (a captured delegate such as <c>parity(x.Id)</c>).
    /// </summary>
    /// <remarks>
    /// A captured delegate has no SQL form: the default <see cref="ExpressionVisitor"/> walk would
    /// visit the delegate member and each argument in sequence, concatenating the delegate's captured
    /// parameter placeholder with the rendered argument into one unbound placeholder (for example
    /// <c>$parityId</c>) that only fails in the driver at execution. Refusing during preparation keeps
    /// the failure early and names the unsupported shape; inline the delegate's logic in the query
    /// expression instead.
    /// </remarks>
    /// <exception cref="NotSupportedException">Always: a delegate invocation cannot be translated to SQL.</exception>
    protected override Expression VisitInvocation(InvocationExpression node)
        => throw new NotSupportedException("Captured delegate invocation is not supported in a SQL projection: a captured delegate cannot be translated to SQL; inline its logic in the query expression instead.");
    /// <summary>Returns the SQL emitted into this visitor's builder.</summary>
    /// <returns>The rendered SQL text.</returns>
    public override string ToString()
    {
        var text = _builder!.ToString();
        Flatten(text);
        return text;
    }

    /// <summary>
    /// Appends the rendered SQL directly to <paramref name="target"/> instead of materialising an
    /// intermediate string. Used where the caller immediately appends the result to a larger builder.
    /// </summary>
    /// <param name="target">The builder that receives the rendered SQL.</param>
    /// <param name="targetRecorder">The target builder's parameter recorder, when it is tracked.</param>
    internal void WriteTo(StringBuilder target, SqlParameterTemplateRecorder? targetRecorder)
        => SqlParameterFragmentRelocation.AppendAtEnd(target, targetRecorder, ToString(), Recorder);

    /// <summary>
    /// Relocates this visitor's fragment-relative occurrences into its recorder: tracked child fragments
    /// are located by their appended text and adopted child visitors by their rendered text.
    /// </summary>
    private void Flatten(string text)
    {
        _renderedText = text;
        if (_capture is null || _flattened)
            return;

        _flattened = true;
        var recorder = Recorder;
        if (recorder is null)
            return;

        if (_tracked is { Count: > 0 })
            SqlParameterFragmentRelocation.Flatten(text, recorder, _tracked, _capture);
        else
            recorder.AdvanceTo(text.Length);

        if (_adopted is null)
            return;

        Dictionary<string, int>? seen = null;
        foreach (var child in _adopted)
        {
            if (child._renderedText is not { } childText
                || child.Recorder is not { OccurrenceCount: > 0 } childRecorder)
            {
                continue;
            }

            seen ??= new Dictionary<string, int>(StringComparer.Ordinal);
            seen.TryGetValue(childText, out var previous);
            seen[childText] = previous + 1;

            var start = SqlParameterFragmentRelocation.IndexOfOccurrence(text, childText, previous);
            if (start < 0)
            {
                _capture.NotifyUnresolved();
                continue;
            }

            recorder.AppendOccurrences(childRecorder, start);
        }
    }


    object ICloneable.Clone()
    {
        return Clone();
    }

    /// <summary>
    /// Creates a fresh visitor with the same options but an empty builder, so a nested expression can
    /// be rendered independently and then appended to the outer SQL.
    /// </summary>
    /// <returns>A new visitor that is not in parameter mode.</returns>
    /// <exception cref="NotSupportedException">The current visitor is in parameter mode.</exception>
    public virtual BaseExpressionVisitor Clone()
    {
        if (_paramMode) throw new NotSupportedException("Cannot clone in param mode");

        var clone = new BaseExpressionVisitor(_options)
        {
            SuppressColumnCollation = SuppressColumnCollation,
            ConverterContext = ConverterContext,
            BooleanSelectProjection = BooleanSelectProjection,
            ForceAlias = ForceAlias,
        };
        Adopt(clone);
        return clone;
    }

    /// <summary>
    /// Releases the resources used by the visitor, returning the pooled builder when applicable.
    /// </summary>
    /// <param name="disposing"><see langword="true"/> to release managed resources.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!_disposedValue)
        {
            if (disposing)
            {
                if (!_paramMode)
                    _sbPool.Return(_builder!);
            }
            _disposedValue = true;
        }
    }
    /// <summary>Returns the pooled builder and releases the visitor's resources.</summary>
    public void Dispose()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }
}
