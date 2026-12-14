using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace NextORM.Core.SourceGenerator;

/// <summary>
/// Production incremental source generator for issue #113 (join alias projection) and issue #160
/// (free mixing of positional and alias joins plus the root alias).
/// <para>
/// The chain model is an ordered list of slots. Slot 1 is the root source (optionally named through
/// <c>.WithAlias(Alias.X)</c>); every later slot is either a positional join (no name) or an alias
/// join (trailing <c>Alias.&lt;Name&gt;</c> marker). For every used schema the generator emits a typed
/// lexical projection/builder pair (<c>AliasProjection_&lt;suffix&gt;</c>/<c>AliasJoin_&lt;suffix&gt;</c>,
/// both <c>public</c>) whose suffix encodes every slot (<c>P{slot}</c> for positional, <c>A{slot}_{name}</c>
/// for alias). Alias steps are emitted as extension methods (the trailing marker makes the inherited
/// positional overload inapplicable); positional steps after an alias step are emitted as generated
/// <c>new</c> instance methods on the builder (an extension method cannot shadow an applicable instance
/// method). Both kinds route through the existing <c>JoinAlias</c> seam. All output lands in the
/// reserved namespace <c>NextORM.Generated.&lt;normalized-assembly-name&gt;</c> together with the public
/// marker class <c>Alias</c>.
/// </para>
/// <para>
/// The pipeline is incremental: a cheap syntactic predicate selects candidate call sites, a transform
/// binds them to a value-equatable model (strings/spans only), and the collected models plus the
/// assembly name drive a single <c>RegisterSourceOutput</c>. Emitted names/members depend only on the
/// ordered slot schema and entity type parameters — never on file order or line numbers.
/// </para>
/// </summary>
[Generator]
internal sealed class JoinAliasGenerator : IIncrementalGenerator
{
    /// <summary>Maximum projection arity supported by <c>Projection&lt;T1..T8&gt;</c>.</summary>
    private const int MaxSlots = 8;

    /// <summary>
    /// Placeholder for the joined type of a correlated source lambda. Its element type is bound
    /// by the lambda body, so the emitted signature carries it as the method type parameter
    /// <c>TJoin</c>. The value is a chain-identity token and never reaches generated source.
    /// </summary>
    private const string InferredJoinTypeName = "$TJoin";

    /// <summary>The correlated APPLY operators whose joined element type can only be inferred (#324).</summary>
    private static readonly string[] CorrelatedApplyOperators = { "CrossApply", "OuterApply" };

    /// <summary>Root of the reserved generated namespace; the consumer assembly name is appended.</summary>
    private const string GeneratedNamespaceRoot = "NextORM.Generated";

    /// <summary>Stable diagnostic id prefix for every rule this generator reports.</summary>
    private const string DiagnosticIdPrefix = "NORMGEN";

    private const string DiagnosticCategory = "NextORM.JoinAlias";

    private static readonly HashSet<string> JoinOperators = new(StringComparer.Ordinal)
    {
        "Join", "LeftJoin", "RightJoin", "FullJoin", "CrossJoin", "CrossApply", "OuterApply"
    };

    /// <summary>
    /// The seven join operators in a stable emission order. A <see cref="HashSet{T}"/> iteration order is
    /// not a contract, and the synthetic root-alias positional transitions must generate identical output
    /// for identical inputs (deterministic incremental output), so they are iterated through this array.
    /// </summary>
    private static readonly string[] JoinOperatorOrder =
    {
        "Join", "LeftJoin", "RightJoin", "FullJoin", "CrossJoin", "CrossApply", "OuterApply"
    };

    private static readonly HashSet<string> ConditionlessOperators = new(StringComparer.Ordinal)
    {
        "CrossJoin", "CrossApply", "OuterApply"
    };

    /// <summary>
    /// The conditional join operators. Only these take a predicate, so only these can appear in the
    /// source-less form (#322) as <c>.Join&lt;TJoin&gt;(condition, Alias.X[, options])</c>; the
    /// source-less conditionless operators stay deferred.
    /// </summary>
    private static readonly HashSet<string> ConditionalJoinOperators = new(StringComparer.Ordinal)
    {
        "Join", "LeftJoin", "RightJoin", "FullJoin"
    };

    /// <summary>
    /// Query-root operators that start a fresh chain from a source argument or an explicit type
    /// argument (<c>From</c>/<c>CreateQueryBuilder</c>/<c>FromSql</c>). Used by
    /// the syntax recovery path (#230) when the source's semantic type is unavailable.
    /// </summary>
    private static readonly HashSet<string> QueryRootOperators = new(StringComparer.Ordinal)
    {
        "From", "CreateQueryBuilder", "FromSql"
    };

    /// <summary>
    /// Operators that preserve the current query element type; used to walk back to the operator that
    /// establishes it (a projection or the query root) when resolving an element type from syntax.
    /// </summary>
    private static readonly HashSet<string> ElementPreservingOperators = new(StringComparer.Ordinal)
    {
        "Where", "GroupBy", "Having", "OrderBy", "OrderByDescending", "ThenBy", "ThenByDescending",
        "Limit", "Offset", "Skip", "Take", "Distinct", "DistinctOn", "AsCte", "AsRecursiveCte",
        "ToCommand", "Prepare", "ForUpdate", "ForShare", "WithKeywordCase", "As"
    };

    /// <summary>Result-type wrappers around a query element type; unwrapped when recovering a root.</summary>
    private static readonly HashSet<string> ElementWrappers = new(StringComparer.Ordinal)
    {
        "Cte", "QueryCommand", "EntityBuilder", "TempTableSource", "MutationCteQuery"
    };

    private static readonly DiagnosticDescriptor DuplicateAlias = new(
        DiagnosticIdPrefix + "001",
        "Duplicate join alias",
        "The join alias '{0}' is already used in this projection",
        DiagnosticCategory,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Aliases are compile-time slot names; every alias in one resulting projection must be unique.");

    private static readonly DiagnosticDescriptor AliasCollision = new(
        DiagnosticIdPrefix + "002",
        "Join alias collides with a generated member",
        "The join alias '{0}' collides with generated member '{1}'",
        DiagnosticCategory,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "An alias must not collide with the retained ItemN members or with another member generated for an alias.");

    private static readonly DiagnosticDescriptor InvalidAliasIdentifier = new(
        DiagnosticIdPrefix + "003",
        "Join alias is not a valid identifier",
        "The join alias '{0}' is not valid under the generated-name escaping policy",
        DiagnosticCategory,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Alias names must be valid C# identifiers and must not contain '_', which is reserved for composing generated type names.");

    private static readonly DiagnosticDescriptor ArityExceeded = new(
        DiagnosticIdPrefix + "004",
        "Alias projection exceeds the maximum arity",
        "The alias projection would have {0} slots; the maximum supported by Projection<T1..T8> is 8",
        DiagnosticCategory,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A ninth slot is rejected; project the accumulated join into a named type and continue from there.");

    private static readonly DiagnosticDescriptor UnapprovedAliasArgument = new(
        DiagnosticIdPrefix + "005",
        "Alias argument is not in the approved form",
        "The join alias argument must use the generated form 'Alias.<Name>'",
        DiagnosticCategory,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Only the generated Alias marker class may supply an alias argument.");

    private static readonly DiagnosticDescriptor AssemblyNameNotNormalizable = new(
        DiagnosticIdPrefix + "006",
        "Assembly name cannot be normalized to a namespace",
        "The source generator cannot derive a namespace from assembly name '{0}': {1}",
        DiagnosticCategory,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The consumer assembly name must contain at least one usable character and normalize to a valid C# identifier.");

    private static readonly DiagnosticDescriptor AliasExtensionCollision = new(
        DiagnosticIdPrefix + "007",
        "Join alias extension signature collision",
        "Two distinct join-alias chains emit extension signature '{0}' with different bodies",
        DiagnosticCategory,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A generated extension signature must identify exactly one body; a same-signature/different-body pair would mask a chain-specific difference (issue #206 class) and must fail loudly instead of being silently merged.");

    private static readonly DiagnosticDescriptor WithAliasNotRoot = new(
        DiagnosticIdPrefix + "008",
        "WithAlias applied to a non-root source",
        "WithAlias names the root source (slot 1); the alias '{0}' is applied after a join or a previous root alias",
        DiagnosticCategory,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "WithAlias is root-only: it must be the first alias step on a plain root source (From<T>, From(string), FromSql, From(Cte<T>), temp table, table function, From(QueryCommand<T>) or a builder), never after a join or a second WithAlias.");

    private static readonly DiagnosticDescriptor AnonymousChainType = new(
        DiagnosticIdPrefix + "009",
        "Join alias over an anonymous projection type",
        "The join alias '{0}' is applied to a chain whose projected type is an anonymous type; project a named type (a DTO/record) instead",
        DiagnosticCategory,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The alias surface emits the chain's concrete projected type in its generated extension signatures, which cannot name an anonymous type. Fail closed with this diagnostic instead of emitting uncompilable source (issue #229).");

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var assemblyName = context.CompilationProvider.Select(static (compilation, _) => compilation.AssemblyName);

        var candidates = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, _) => IsCandidate(node),
            static (ctx, ct) => Transform(ctx, ct))
            .Collect();

        context.RegisterSourceOutput(
            assemblyName.Combine(candidates),
            static (spc, source) => Execute(spc, source.Left, source.Right));
    }

    // ---------------------------------------------------------------------------------------------
    // Pipeline: predicate, transform and chain resolution.
    // ---------------------------------------------------------------------------------------------

    /// <summary>
    /// Cheap syntactic predicate. A candidate is one of the seven join operators that either (a) ends
    /// in an <c>Alias</c>-rooted argument (an alias step) or (b) is itself invoked on another join call
    /// (a positional step that may extend an alias chain). A plain positional join over a source or a
    /// variable is not a candidate: it cannot introduce an alias.
    /// </summary>
    private static bool IsCandidate(SyntaxNode node)
    {
        if (node is not InvocationExpressionSyntax invocation) return false;
        if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess) return false;
        if (memberAccess.Name is not SimpleNameSyntax name) return false;

        var arguments = invocation.ArgumentList.Arguments;

        if (string.Equals(name.Identifier.ValueText, "WithAlias", StringComparison.Ordinal))
            return arguments.Count == 1 && IsAliasRootedMemberAccess(arguments[0].Expression);

        if (!JoinOperators.Contains(name.Identifier.ValueText)) return false;
        if (name is GenericNameSyntax generic && generic.TypeArgumentList.Arguments.Count != 1) return false;

        if (arguments.Count is < 1 or > 4) return false;

        if (IsAliasRootedMemberAccess(arguments[arguments.Count - 1].Expression)) return true;

        // #322: the source-less form takes its optional join options AFTER the alias marker, so the
        // marker is no longer the last argument: `.Join<TJoin>(condition, Alias.X, options)`.
        if (ConditionalJoinOperators.Contains(name.Identifier.ValueText)
            && arguments.Count == 3
            && IsAliasRootedMemberAccess(arguments[1].Expression))
        {
            return true;
        }

        // A positional step can extend an alias chain held in a variable (for example
        // `var a = root.Join<X>(..., Alias.X); a.Join(y, ...)`). The receiver is then an identifier
        // rather than a syntactic invocation, so the call site cannot be recognised syntactically; the
        // semantic transform resolves the identifier's type/initializer and only emits a transition when
        // the receiver chain actually carries an alias (a pure positional chain stays untouched).
        return memberAccess.Expression is InvocationExpressionSyntax or ParenthesizedExpressionSyntax or IdentifierNameSyntax;
    }

    /// <summary>True when the expression is a member-access chain whose root identifier is <c>Alias</c>.</summary>
    private static bool IsAliasRootedMemberAccess(ExpressionSyntax expression)
    {
        while (expression is MemberAccessExpressionSyntax memberAccess) expression = memberAccess.Expression;
        return expression is IdentifierNameSyntax identifier
            && string.Equals(identifier.Identifier.ValueText, "Alias", StringComparison.Ordinal);
    }

    /// <summary>
    /// Binds a candidate call site to a value-equatable <see cref="Candidate"/>. Returns <c>null</c> for
    /// shapes the generator intentionally does not handle.
    /// </summary>
    private static Candidate? Transform(GeneratorSyntaxContext ctx, CancellationToken ct)
    {
        var invocation = (InvocationExpressionSyntax)ctx.Node;
        var semanticModel = ctx.SemanticModel;
        var memberAccess = (MemberAccessExpressionSyntax)invocation.Expression;
        var name = (SimpleNameSyntax)memberAccess.Name;
        var operation = name.Identifier.ValueText;
        var arguments = invocation.ArgumentList.Arguments;
        var lastExpression = arguments[arguments.Count - 1].Expression;
        var location = ToAliasLocation(lastExpression.GetLocation());

        if (string.Equals(operation, "WithAlias", StringComparison.Ordinal))
        {
            // Root alias (issue #160, Phase 2): '.WithAlias(Alias.X)' names slot 1 on a plain root
            // source. A bare repository also starts a root; any join or previous root alias is a
            // misuse reported as NORMGEN008 (the runtime seam keeps the same guard as a failsafe).
            if (!TryReadAliasArgument(lastExpression, out var rootAlias))
                return new Candidate(false, string.Empty, null, location);

            var rootReceiver = ResolveAliasRoot(memberAccess.Expression, semanticModel, ct);
            if (rootReceiver is null) return null;

            if (rootReceiver.RootAlias is not null || rootReceiver.Steps.Count > 0)
                return new Candidate(true, rootAlias, null, location, RootMisuse: true);

            return new Candidate(true, rootAlias, rootReceiver with { RootAlias = rootAlias }, location);
        }

        if (TryLocateMarker(name, arguments, out var markerIndex, out var sourceLess))
        {
            var markerExpression = arguments[markerIndex].Expression;
            var markerLocation = ToAliasLocation(markerExpression.GetLocation());

            if (!TryReadAliasArgument(markerExpression, out var alias))
            {
                // 'Alias.<identifier>' is the approved form; anything else rooted at Alias (for example
                // 'Alias.Buyer<int>' or 'Alias.Buyer.Approver') is a hard error.
                return new Candidate(false, string.Empty, null, markerLocation);
            }

            if (!JoinOperators.Contains(operation)) return null;

            var conditionless = ConditionlessOperators.Contains(operation);
            if (sourceLess)
            {
                // #322 scopes source-less aliases to the conditional operators; a source-less
                // Cross/Apply alias has no seam and stays deferred, so it is silently not handled.
                if (conditionless) return null;
            }
            else if (conditionless ? arguments.Count != 2 : arguments.Count != 3)
            {
                return null;
            }

            if (!TryGetJoinedType(invocation, name, semanticModel, ct, sourceLess, out var joined, out var isCte, out var inferred)) return null;

            var receiver = ResolveChain(memberAccess.Expression, semanticModel, ct);
            if (receiver is null) return null;

            // Slot is assigned by Append (root is slot 1, this step is the next one).
            var step = new ChainStep(StepKind.Alias, alias, inferred ? InferredJoinTypeName : Display(joined), operation, conditionless, isCte, sourceLess, 0, markerLocation);
            return new Candidate(true, alias, Append(receiver, step), markerLocation);
        }

        // A positional step. It only matters when it extends a chain that already carries an alias; a
        // pure positional chain is handled by the core engine and is left untouched.
        if (!JoinOperators.Contains(operation)) return null;

        var positionalConditionless = ConditionlessOperators.Contains(operation);
        if (positionalConditionless ? arguments.Count is < 1 or > 2 : arguments.Count is < 2 or > 3) return null;

        var receiverChain = ResolveChain(memberAccess.Expression, semanticModel, ct);
        if (receiverChain is null || !receiverChain.HasAlias) return null;

        if (!TryGetJoinedType(invocation, name, semanticModel, ct, sourceLess: false, out var positionalJoined, out var positionalIsCte, out var positionalInferred)) return null;

        // Slot is assigned by Append (root is slot 1, this step is the next one).
        var positionalStep = new ChainStep(StepKind.Positional, string.Empty, positionalInferred ? InferredJoinTypeName : Display(positionalJoined), operation, positionalConditionless, positionalIsCte, false, 0, location);
        return new Candidate(true, string.Empty, Append(receiverChain, positionalStep), location);
    }

    private static ChainModel Append(ChainModel chain, ChainStep step)
    {
        var steps = new ChainStep[chain.Steps.Count + 1];
        for (var i = 0; i < chain.Steps.Count; i++) steps[i] = chain.Steps[i];

        // Defect A (slot model): root is slot 1 and every actual joined source consumes exactly the
        // next absolute slot, whether or not it is named; naming the root never consumes a slot, so
        // the first joined source is always slot 2. Append derives the slot from the receiver chain
        // instead of trusting the call site, so generator (here) and runtime (JoinSlot attribute)
        // use one explicit, contiguous model.
        steps[chain.Steps.Count] = step with { Slot = chain.Steps.Count + 2 };
        return chain with { Steps = new EquatableArray<ChainStep>(steps) };
    }

    private static ChainModel? ResolveAliasRoot(ExpressionSyntax receiver, SemanticModel semanticModel, CancellationToken ct)
    {
        var repository = GetRepositoryType(semanticModel.GetTypeInfo(receiver, ct).Type, semanticModel.Compilation);
        return repository is null
            ? ResolveChain(receiver, semanticModel, ct)
            : new ChainModel(Display(repository.TypeArguments[0]), null, EquatableArray<ChainStep>.Empty);
    }

    /// <summary>Rebuilds the ordered slot chain ending at the receiver expression.</summary>
    private static ChainModel? ResolveChain(ExpressionSyntax expression, SemanticModel semanticModel, CancellationToken ct)
    {
        switch (expression)
        {
            case ParenthesizedExpressionSyntax parenthesized:
                return ResolveChain(parenthesized.Expression, semanticModel, ct);

            case InvocationExpressionSyntax invocation:
                if (TryReadRootAlias(invocation, out var rootReceiver, out var rootAlias))
                {
                    var rooted = ResolveAliasRoot(rootReceiver, semanticModel, ct);
                    if (rooted is null || rooted.RootAlias is not null || rooted.Steps.Count > 0) return null;
                    return rooted with { RootAlias = rootAlias };
                }

                if (TryReadStep(invocation, semanticModel, ct, out var receiver, out var step))
                {
                    var previous = ResolveChain(receiver, semanticModel, ct);
                    if (previous is null) return null;

                    return Append(previous, step);
                }

                break;

            case IdentifierNameSyntax identifier:
                return ResolveIdentifier(identifier, semanticModel, ct);
        }

        if (semanticModel.GetTypeInfo(expression, ct).Type is INamedTypeSymbol builder && builder.TypeKind != TypeKind.Error
            && !IsUnboundGenericRoot(builder, expression, semanticModel, ct))
            return ResolveBuilderSymbol(builder);

        // #230: the expression's type is unavailable because it depends on a generated builder type that
        // does not exist on the generator's input pass (e.g. `ctx.From(cte)` where the CTE was built from
        // an aliased chain). Recover the query root from syntax so a downstream alias chain is still
        // discovered instead of being silently dropped.
        if (expression is InvocationExpressionSyntax rootInvocation)
            return ResolveRootFromSyntax(rootInvocation, semanticModel, ct);

        return null;
    }

    /// <summary>
    /// Detects a builder type whose root element is a type parameter the source cannot have
    /// bound. When a source argument is error-typed (it depends on generated types that do not
    /// exist on the input pass), overload resolution can bind an arbitrary generic overload and
    /// leave its type parameter uninferred, surfacing a builder of
    /// <c>EntityBuilder&lt;TEntity&gt;</c> instead of an error type. Accepting it would emit a
    /// generic surface in place of the syntax recovery below, which recovers the named element
    /// type. A legitimately generic caller (a generic method or type in the source) binds the
    /// parameter to one of its own type parameters, so the enclosing-declaration check separates
    /// the two cases.
    /// </summary>
    private static bool IsUnboundGenericRoot(INamedTypeSymbol builder, ExpressionSyntax expression, SemanticModel semanticModel, CancellationToken ct)
    {
        if (builder.TypeArguments.Length == 0 || builder.TypeArguments[0] is not ITypeParameterSymbol rootParameter)
            return false;

        if (semanticModel.GetSymbolInfo(expression, ct).Symbol is not IMethodSymbol method)
            return false;

        var inferred = false;
        foreach (var typeArgument in method.TypeArguments)
        {
            if (SymbolEqualityComparer.Default.Equals(typeArgument, rootParameter))
            {
                inferred = true;
                break;
            }
        }

        if (!inferred)
            return false;

        foreach (var ancestor in expression.Ancestors())
        {
            ISymbol? enclosed = ancestor switch
            {
                TypeDeclarationSyntax type => semanticModel.GetDeclaredSymbol(type, ct),
                MethodDeclarationSyntax methodDecl => semanticModel.GetDeclaredSymbol(methodDecl, ct),
                LocalFunctionStatementSyntax localFunction => semanticModel.GetDeclaredSymbol(localFunction, ct),
                AccessorDeclarationSyntax accessor => semanticModel.GetDeclaredSymbol(accessor, ct),
                ConstructorDeclarationSyntax constructor => semanticModel.GetDeclaredSymbol(constructor, ct),
                _ => null,
            };

            var parameters = enclosed switch
            {
                INamedTypeSymbol named => named.TypeParameters,
                IMethodSymbol declaredMethod => declaredMethod.TypeParameters,
                _ => default,
            };

            if (parameters.IsDefaultOrEmpty)
                continue;

            foreach (var parameter in parameters)
            {
                if (SymbolEqualityComparer.Default.Equals(parameter, rootParameter))
                    return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Recovers a fresh chain root from a query-root invocation (<c>From</c>/<c>CreateQueryBuilder</c>/
    /// <c>FromSql</c>) when its semantic type is unavailable because it depends on
    /// a generated builder type. The root's element type is read from the explicit type argument or the
    /// source argument, entirely from syntax; the new chain carries no join aliases.
    /// </summary>
    private static ChainModel? ResolveRootFromSyntax(InvocationExpressionSyntax invocation, SemanticModel semanticModel, CancellationToken ct)
    {
        if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess) return null;
        if (memberAccess.Name is not SimpleNameSyntax name) return null;
        if (!QueryRootOperators.Contains(name.Identifier.ValueText)) return null;

        var elementType = ResolveQueryElementType(invocation, semanticModel, ct);
        if (elementType is null) return null;

        return new ChainModel(Display(elementType), null, EquatableArray<ChainStep>.Empty);
    }

    /// <summary>
    /// Best-effort recovery of a query's element type from syntax, used only when the semantic type is
    /// unavailable (error type). Walks back through element-preserving operators to the projection that
    /// establishes the element type (its lambda body type), or to the query root's explicit type argument
    /// / source element type. Returns <c>null</c> when the shape cannot be recovered.
    /// </summary>
    private static ITypeSymbol? ResolveQueryElementType(ExpressionSyntax expression, SemanticModel semanticModel, CancellationToken ct)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized) expression = parenthesized.Expression;

        if (expression is IdentifierNameSyntax identifier)
            return ResolveIdentifierElementType(identifier, semanticModel, ct);

        if (expression is InvocationExpressionSyntax invocation
            && invocation.Expression is MemberAccessExpressionSyntax memberAccess
            && memberAccess.Name is SimpleNameSyntax name)
        {
            var operation = name.Identifier.ValueText;

            if (ElementPreservingOperators.Contains(operation))
                return ResolveQueryElementType(memberAccess.Expression, semanticModel, ct);

            if (QueryRootOperators.Contains(operation))
            {
                if (name is GenericNameSyntax generic && generic.TypeArgumentList.Arguments.Count == 1
                    && semanticModel.GetTypeInfo(generic.TypeArgumentList.Arguments[0], ct).Type is { } explicitType)
                {
                    return explicitType;
                }

                var arguments = invocation.ArgumentList.Arguments;
                if (arguments.Count > 0)
                    return ResolveQueryElementType(arguments[0].Expression, semanticModel, ct);

                return null;
            }

            // No operator-name knowledge: an operator that establishes a new query element type reports
            // it through its resolved return type (`QueryCommand<T>`, `EntityBuilder<T>`, `Cte<T>`, …),
            // whatever it is called. On the generator's input pass that return type is often unavailable,
            // because the receiver is a builder type this same generator emits (error type), and an
            // unresolved extension call surfaces as a bare type parameter (`QueryCommand<TResult>`); in
            // both cases the projection lambda in the arguments carries the element type.
            var elementType = UnwrapElement(semanticModel.GetTypeInfo(invocation, ct).Type);

            if (elementType is { TypeKind: not TypeKind.Error and not TypeKind.TypeParameter })
                return elementType;

            // A join's lambdas are sources and conditions, never projections: it extends the slot list
            // instead of establishing a new element type, so it must not be read through the projection rule.
            if (JoinOperators.Contains(operation))
                return elementType;

            // A bare type parameter stays when no projection lambda exists: it is the element type of a
            // legitimately generic query helper rather than an unresolved operator.
            return ResolveProjectionElementType(invocation, semanticModel, ct) ?? elementType;
        }

        return UnwrapElement(semanticModel.GetTypeInfo(expression, ct).Type);
    }

    /// <summary>
    /// Recovers the projection type of an operator from its own arguments, without knowing the operator's
    /// name: the first single-parameter lambda whose body is a value. A predicate lambda returns
    /// <c>bool</c>, and a join predicate takes two parameters, so neither is mistaken for a projection.
    /// Used only when the invocation's resolved return type is unavailable or unbound.
    /// </summary>
    private static ITypeSymbol? ResolveProjectionElementType(InvocationExpressionSyntax invocation, SemanticModel semanticModel, CancellationToken ct)
    {
        foreach (var argument in invocation.ArgumentList.Arguments)
        {
            if (LambdaParameterCount(argument.Expression) != 1) continue;
            if (GetLambdaBody(argument.Expression) is not { } body) continue;

            if (semanticModel.GetTypeInfo(body, ct).Type is { TypeKind: not TypeKind.Error } projected
                && projected.SpecialType is not SpecialType.System_Boolean and not SpecialType.System_Void)
            {
                return projected;
            }
        }

        return null;
    }

    private static int LambdaParameterCount(ExpressionSyntax expression) => expression switch
    {
        SimpleLambdaExpressionSyntax => 1,
        ParenthesizedLambdaExpressionSyntax parenthesized => parenthesized.ParameterList.Parameters.Count,
        _ => 0
    };

    /// <summary>Resolves a local variable initializer or a parameter's declared type to its element type.</summary>
    private static ITypeSymbol? ResolveIdentifierElementType(IdentifierNameSyntax identifier, SemanticModel semanticModel, CancellationToken ct)
    {
        var symbol = semanticModel.GetSymbolInfo(identifier, ct).Symbol;
        var reference = symbol?.DeclaringSyntaxReferences.FirstOrDefault();
        if (reference is null) return null;

        if (symbol is ILocalSymbol && reference.GetSyntax(ct) is VariableDeclaratorSyntax declarator && declarator.Initializer is not null)
            return ResolveQueryElementType(declarator.Initializer.Value, semanticModel, ct);

        if (symbol is IParameterSymbol && reference.GetSyntax(ct) is ParameterSyntax parameter && parameter.Type is not null)
            return UnwrapElement(semanticModel.GetTypeInfo(parameter.Type, ct).Type);

        return null;
    }

    private static ExpressionSyntax? GetLambdaBody(ExpressionSyntax expression) => expression switch
    {
        SimpleLambdaExpressionSyntax simple => simple.Body as ExpressionSyntax,
        ParenthesizedLambdaExpressionSyntax parenthesized => parenthesized.Body as ExpressionSyntax,
        _ => null
    };

    /// <summary>Unwraps a result wrapper (<c>Cte&lt;T&gt;</c>/<c>QueryCommand&lt;T&gt;</c>/…) to its element type.</summary>
    private static ITypeSymbol? UnwrapElement(ITypeSymbol? type)
        => type is INamedTypeSymbol { TypeArguments.Length: 1 } named && ElementWrappers.Contains(named.Name)
            ? named.TypeArguments[0]
            : null;

    /// <summary>
    /// Recovers the chain root the generator understands from a builder type: a plain
    /// <c>EntityBuilder&lt;T&gt;</c> (slot 1), or a positional prefix accumulated in the core
    /// <c>JoinedEntityBuilder&lt;T1..Tn&gt;</c> (slot 1 plus n-1 positional slots). Generated
    /// <c>AliasJoin_*</c> types are recovered by <see cref="ResolveFromTypeSyntax"/>.
    /// </summary>
    private static ChainModel? ResolveBuilderSymbol(INamedTypeSymbol builder)
    {
        if (builder.Name == "EntityBuilder"
            && builder.TypeArguments.Length == 1
            && builder.TypeArguments[0] is { } entity)
        {
            return new ChainModel(Display(entity), null, EquatableArray<ChainStep>.Empty);
        }

        if (builder.Name == "JoinedEntityBuilder" && builder.TypeArguments.Length is >= 2 and <= MaxSlots)
        {
            var steps = new ChainStep[builder.TypeArguments.Length - 1];
            for (var i = 1; i < builder.TypeArguments.Length; i++)
            {
                // A positional prefix already wrote its slots into the builder type: the root argument
                // is slot 1 and each later type argument consumes the next absolute slot.
                steps[i - 1] = new ChainStep(StepKind.Positional, string.Empty, Display(builder.TypeArguments[i]), "Join", false, JoinSourceKind.Builder, false, i + 1, default);
            }

            return new ChainModel(Display(builder.TypeArguments[0]), null, new EquatableArray<ChainStep>(steps));
        }

        return null;
    }

    /// <summary>
    /// Reads a root-alias step (<c>.WithAlias(Alias.X)</c>) from an invocation, returning the receiver
    /// expression and the alias name. Unlike a join step it carries no operator or joined type: it names
    /// the existing slot 1, so the chain model stores it as <see cref="ChainModel.RootAlias"/>.
    /// </summary>
    private static bool TryReadRootAlias(InvocationExpressionSyntax invocation, out ExpressionSyntax receiver, out string alias)
    {
        receiver = null!;
        alias = string.Empty;

        if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess) return false;
        if (memberAccess.Name is not SimpleNameSyntax name
            || !string.Equals(name.Identifier.ValueText, "WithAlias", StringComparison.Ordinal)) return false;

        var arguments = invocation.ArgumentList.Arguments;
        if (arguments.Count != 1) return false;
        if (!TryReadAliasArgument(arguments[0].Expression, out alias)) return false;

        receiver = memberAccess.Expression;
        return true;
    }

    /// <summary>
    /// Locates the alias-marker argument of a join step and reports the call form. The marker is normally
    /// the last argument (the source-explicit form). Since #322 the source-less conditional form takes
    /// its optional <c>Action&lt;JoinOptions&gt;</c> AFTER the marker, so there the marker sits at index 1
    /// with no source argument in front of it: <c>.Join&lt;TJoin&gt;(condition, Alias.X, options)</c>.
    /// </summary>
    /// <param name="name">The invoked member name (the operator).</param>
    /// <param name="arguments">The invocation arguments.</param>
    /// <param name="markerIndex">The zero-based index of the argument carrying the marker.</param>
    /// <param name="sourceLess">True for the source-less form (no source argument precedes the condition).</param>
    /// <returns>True when an alias-marker argument was located in an approved syntactic position.</returns>
    private static bool TryLocateMarker(
        SimpleNameSyntax name,
        SeparatedSyntaxList<ArgumentSyntax> arguments,
        out int markerIndex,
        out bool sourceLess)
    {
        markerIndex = -1;
        sourceLess = false;

        var last = arguments.Count - 1;
        if (last >= 0 && IsAliasRootedMemberAccess(arguments[last].Expression))
        {
            markerIndex = last;

            // A source-explicit conditional step is exactly `source, condition, marker`; a conditional
            // step with only `condition, marker` cannot be source-explicit, so it is the source-less form.
            sourceLess = ConditionalJoinOperators.Contains(name.Identifier.ValueText) && arguments.Count == 2;
            return true;
        }

        if (ConditionalJoinOperators.Contains(name.Identifier.ValueText)
            && arguments.Count == 3
            && IsAliasRootedMemberAccess(arguments[1].Expression))
        {
            markerIndex = 1;
            sourceLess = true;
            return true;
        }

        return false;
    }

    /// <summary>Reads one slot step (alias or positional) from an invocation, returning its receiver.</summary>
    private static bool TryReadStep(
        InvocationExpressionSyntax invocation,
        SemanticModel semanticModel,
        CancellationToken ct,
        out ExpressionSyntax receiver,
        out ChainStep step)
    {
        receiver = null!;
        step = null!;

        if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess) return false;
        if (memberAccess.Name is not SimpleNameSyntax name || !JoinOperators.Contains(name.Identifier.ValueText)) return false;

        var operation = name.Identifier.ValueText;
        var arguments = invocation.ArgumentList.Arguments;
        if (arguments.Count == 0) return false;

        var conditionless = ConditionlessOperators.Contains(operation);
        var lastExpression = arguments[arguments.Count - 1].Expression;

        if (TryLocateMarker(name, arguments, out var markerIndex, out var sourceLess))
        {
            var markerExpression = arguments[markerIndex].Expression;
            if (!TryReadAliasArgument(markerExpression, out var alias)) return false;

            if (sourceLess)
            {
                // The source-less alias form is conditional-only; source-less Cross/Apply is deferred.
                if (conditionless) return false;
            }
            else if (conditionless ? arguments.Count != 2 : arguments.Count != 3)
            {
                return false;
            }

            if (!TryGetJoinedType(invocation, name, semanticModel, ct, sourceLess, out var joined, out var sourceKind, out var inferred)) return false;

            receiver = memberAccess.Expression;
            // Slot is assigned by Append (root is slot 1, this step is the next one).
            step = new ChainStep(StepKind.Alias, alias, inferred ? InferredJoinTypeName : Display(joined), operation, conditionless, sourceKind, sourceLess, 0, ToAliasLocation(markerExpression.GetLocation()));
            return true;
        }

        if (conditionless ? arguments.Count is < 1 or > 2 : arguments.Count is < 2 or > 3) return false;
        if (!TryGetJoinedType(invocation, name, semanticModel, ct, sourceLess: false, out var positionalJoined, out var positionalSourceKind, out var positionalInferred)) return false;

        receiver = memberAccess.Expression;
        // Slot is assigned by Append (root is slot 1, this step is the next one).
        step = new ChainStep(StepKind.Positional, string.Empty, positionalInferred ? InferredJoinTypeName : Display(positionalJoined), operation, conditionless, positionalSourceKind, false, 0, ToAliasLocation(lastExpression.GetLocation()));
        return true;
    }

    /// <summary>Resolves a local variable initializer or a parameter's generated builder type.</summary>
    private static ChainModel? ResolveIdentifier(IdentifierNameSyntax identifier, SemanticModel semanticModel, CancellationToken ct)
    {
        var symbol = semanticModel.GetSymbolInfo(identifier, ct).Symbol;
        var reference = symbol?.DeclaringSyntaxReferences.FirstOrDefault();
        if (reference is null) return null;

        if (symbol is ILocalSymbol && reference.GetSyntax(ct) is VariableDeclaratorSyntax declarator && declarator.Initializer is not null)
            return ResolveChain(declarator.Initializer.Value, semanticModel, ct);

        if (symbol is IParameterSymbol && reference.GetSyntax(ct) is ParameterSyntax parameter && parameter.Type is not null)
            return ResolveFromTypeSyntax(parameter.Type, semanticModel, ct);

        return null;
    }

    /// <summary>
    /// Recovers a chain from a written generated builder type (<c>AliasJoin_&lt;suffix&gt;&lt;...&gt;</c>).
    /// The suffix encodes every slot as <c>P{slot}</c> or <c>A{slot}_{name}</c>; the leading kind letter
    /// makes the parse unambiguous (an alias name may not contain '_').
    /// </summary>
    private static ChainModel? ResolveFromTypeSyntax(TypeSyntax type, SemanticModel semanticModel, CancellationToken ct)
    {
        var generic = GetRightmostGenericName(type);
        if (generic is not null && generic.Identifier.ValueText.StartsWith("AliasJoin_", StringComparison.Ordinal))
        {
            var suffix = generic.Identifier.ValueText.Substring("AliasJoin_".Length);
            if (suffix.Length == 0) return null;
            if (!TryParseSuffix(suffix, out var tokens)) return null;

            var typeArguments = generic.TypeArgumentList.Arguments;
            if (typeArguments.Count != tokens.Count) return null;
            if (semanticModel.GetTypeInfo(typeArguments[0], ct).Type is not INamedTypeSymbol baseType) return null;

            var rootAlias = tokens[0].Kind == StepKind.Alias ? tokens[0].Name : null;
            var steps = new ChainStep[tokens.Count - 1];
            for (var i = 1; i < tokens.Count; i++)
            {
                if (semanticModel.GetTypeInfo(typeArguments[i], ct).Type is not INamedTypeSymbol joined) return null;
                // Defect A: carry the absolute slot parsed from the written type, so a chain recovered
                // from a builder type is identical to one recovered from the fluent expression.
                steps[i - 1] = new ChainStep(tokens[i].Kind, tokens[i].Name, Display(joined), "Join", false, JoinSourceKind.Builder, false, tokens[i].Slot, default);
            }

            return new ChainModel(Display(baseType), rootAlias, new EquatableArray<ChainStep>(steps));
        }

        if (semanticModel.GetTypeInfo(type, ct).Type is INamedTypeSymbol builder)
            return ResolveBuilderSymbol(builder);

        return null;
    }

    /// <summary>Parses a slot-encoded suffix into (kind, name, slot) tokens; slot must equal 1-based index.</summary>
    private static bool TryParseSuffix(string suffix, out List<(StepKind Kind, string Name, int Slot)> tokens)
    {
        tokens = new List<(StepKind, string, int)>();
        var parts = suffix.Split('_');
        var index = 0;
        while (index < parts.Length)
        {
            var part = parts[index];
            if (part.Length < 2) return false;

            var kind = part[0];
            if (!int.TryParse(part.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out var slot) || slot < 1)
                return false;

            if (kind == 'P')
            {
                tokens.Add((StepKind.Positional, string.Empty, slot));
                index += 1;
            }
            else if (kind == 'A')
            {
                if (index + 1 >= parts.Length) return false;
                var alias = parts[index + 1];
                if (alias.Length == 0) return false;
                tokens.Add((StepKind.Alias, alias, slot));
                index += 2;
            }
            else
            {
                return false;
            }

            if (tokens[tokens.Count - 1].Slot != tokens.Count) return false;
        }

        return tokens.Count > 0;
    }

    /// <summary>Returns the right-most generic name of a possibly qualified type syntax.</summary>
    private static GenericNameSyntax? GetRightmostGenericName(TypeSyntax type) => type switch
    {
        GenericNameSyntax generic => generic,
        QualifiedNameSyntax qualified => GetRightmostGenericName(qualified.Right),
        AliasQualifiedNameSyntax alias => GetRightmostGenericName(alias.Name),
        _ => null
    };

    /// <summary>
    /// Resolves the joined entity type: from the explicit generic type argument when present, otherwise
    /// from the builder, CTE, or repository source argument. <paramref name="sourceKind"/> identifies
    /// the overload to generate. <paramref name="sourceLess"/> marks the #322 form, which has no source argument at
    /// all: argument zero is then the join condition and must never be read as a source.
    /// </summary>
    private static bool TryGetJoinedType(
        InvocationExpressionSyntax invocation,
        SimpleNameSyntax name,
        SemanticModel semanticModel,
        CancellationToken ct,
        bool sourceLess,
        out ITypeSymbol joined,
        out JoinSourceKind sourceKind,
        out bool inferred)
    {
        joined = null!;
        sourceKind = JoinSourceKind.Builder;
        inferred = false;

        var arguments = invocation.ArgumentList.Arguments;
        if (arguments.Count == 0) return false;

        if (name.Identifier.ValueText == "CrossJoin" && IsLambdaSource(arguments[0].Expression))
        {
            // The generated shape is inferred from the receiver and the one-parameter TVF factory.
            if (LambdaParameterCount(arguments[0].Expression) != 1) return false;
            inferred = true;
            return true;
        }

        var sourceType = sourceLess ? null : semanticModel.GetTypeInfo(arguments[0].Expression, ct).Type;
        var repositoryType = GetRepositoryType(sourceType, semanticModel.Compilation);

        if (name is GenericNameSyntax generic)
        {
            if (generic.TypeArgumentList.Arguments.Count != 1) return false;
            var explicitType = semanticModel.GetTypeInfo(generic.TypeArgumentList.Arguments[0], ct).Type;
            if (explicitType is null) return false;
            joined = explicitType;
            if (repositoryType is not null)
                sourceKind = JoinSourceKind.Repository;
            else if (sourceType is INamedTypeSymbol named && IsCteSource(named, semanticModel))
                sourceKind = JoinSourceKind.Cte;
            return true;
        }

        // Source inference from argument zero only exists for the source-explicit form; the source-less
        // form requires the explicit `<TJoin>` type argument.
        if (sourceLess) return false;

        // A correlated source takes a lambda instead of a builder/CTE descriptor. Its element
        // type lives in the lambda body, so it is carried as the method type parameter TJoin.
        if (IsLambdaSource(arguments[0].Expression))
        {
            inferred = true;
            return true;
        }

        if (repositoryType is not null)
        {
            joined = repositoryType.TypeArguments[0];
            sourceKind = JoinSourceKind.Repository;
            return true;
        }

        if (sourceType is INamedTypeSymbol source
            && source.TypeArguments.Length == 1
            && (IsCteSource(source, semanticModel) || source.Name == "EntityBuilder"))
        {
            joined = source.TypeArguments[0];
            if (IsCteSource(source, semanticModel)) sourceKind = JoinSourceKind.Cte;
            return true;
        }

        // A descriptor built from an aliased chain carries a generated alias-extension type that does not
        // exist on the generator's input pass, so its semantic type is an error type — the same #230
        // situation the root path recovers from syntax. Recovering here keeps `Alias.<Name>` emitted when
        // an aliased chain is consumed as a joined source instead of being silently dropped.
        if (sourceType is null or { TypeKind: TypeKind.Error })
        {
            if (ResolveQueryElementType(arguments[0].Expression, semanticModel, ct) is { TypeKind: not TypeKind.Error } recovered)
            {
                joined = recovered;
                if (IsCteDescriptorSyntax(arguments[0].Expression)) sourceKind = JoinSourceKind.Cte;
                return true;
            }
        }

        return false;
    }

    private static INamedTypeSymbol? GetRepositoryType(ITypeSymbol? sourceType, Compilation compilation)
    {
        if (sourceType is null || compilation.GetTypeByMetadataName("NextORM.Core.IRepository`1") is not { } repositoryType)
            return null;

        if (sourceType is INamedTypeSymbol named && SymbolEqualityComparer.Default.Equals(named.ConstructedFrom, repositoryType))
            return named;

        return sourceType.AllInterfaces.FirstOrDefault(candidate =>
            SymbolEqualityComparer.Default.Equals(candidate.ConstructedFrom, repositoryType));
    }

    /// <summary>
    /// Syntax-only CTE test for the error-type fallback: the descriptor factory (<c>AsCte</c> /
    /// <c>AsRecursiveCte</c>) is the outermost call of the variable's initializer, or of the argument the
    /// query root wraps. A derived query or a builder source answers <see langword="false"/>.
    /// </summary>
    private static bool IsCteDescriptorSyntax(ExpressionSyntax expression)
    {
        while (true)
        {
            switch (expression)
            {
                case ParenthesizedExpressionSyntax parenthesized:
                    expression = parenthesized.Expression;
                    continue;

                // ctx.From(cte) / ctx.From(derived): the descriptor is the argument.
                case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "From" } } invocation:
                    expression = invocation.ArgumentList.Arguments[0].Expression;
                    continue;

                case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax call }:
                    if (call.Name.Identifier.ValueText is "AsCte" or "AsRecursiveCte") return true;
                    if (call.Name.Identifier.ValueText is "ToCommand" or "Prepare")
                    {
                        expression = call.Expression;
                        continue;
                    }

                    return false;

                case IdentifierNameSyntax identifier:
                    return InitializerIsCte(identifier);

                default:
                    return false;
            }
        }
    }

    /// <summary>Finds the <c>var</c> declaration of <paramref name="identifier"/> and tests its initializer.</summary>
    private static bool InitializerIsCte(IdentifierNameSyntax identifier)
    {
        var scope = identifier.Ancestors().FirstOrDefault(static a =>
            a is MethodDeclarationSyntax or LocalFunctionStatementSyntax or AccessorDeclarationSyntax
            or GlobalStatementSyntax);

        if (scope is null) return false;

        var name = identifier.Identifier.ValueText;
        foreach (var declarator in scope.DescendantNodes().OfType<VariableDeclaratorSyntax>())
        {
            if (!string.Equals(declarator.Identifier.ValueText, name, StringComparison.Ordinal)) continue;
            if (declarator.Initializer is null) continue;
            return IsCteDescriptorSyntax(declarator.Initializer.Value);
        }

        return false;
    }

    /// <summary>True when the argument is a lambda source.</summary>
    private static bool IsLambdaSource(ExpressionSyntax expression)
        => expression is SimpleLambdaExpressionSyntax or ParenthesizedLambdaExpressionSyntax;

    /// <summary>
    /// True when the joined type of <paramref name="step"/> is the correlated-source placeholder:
    /// the element type is the emitted method's own <c>TJoin</c> type parameter.
    /// </summary>
    private static bool IsInferredJoin(ChainStep step)
        => string.Equals(step.JoinedType, InferredJoinTypeName, StringComparison.Ordinal);

    private static bool IsCorrelatedCrossJoin(ChainStep step)
        => step.Operator == "CrossJoin" && IsInferredJoin(step);

    /// <summary>
    /// True when the chain up to and including <paramref name="count"/> contains a correlated-source
    /// placeholder, so the transition's concrete slot types are not all known to the generator and its
    /// signature must be emitted generically.
    /// </summary>
    private static bool HasInferredJoin(ChainModel chain, int count)
    {
        for (var i = 0; i <= count && i < chain.Steps.Count; i++)
        {
            if (IsInferredJoin(chain.Steps[i])) return true;
        }

        return false;
    }

    /// <summary>
    /// True when the joined source argument is a typed CTE descriptor <c>Cte&lt;T&gt;</c> by symbol identity.
    /// A simple name match would misrecognize an unrelated user type named <c>Cte</c> (R159-10 negative).
    /// </summary>
    private static bool IsCteSource(INamedTypeSymbol type, SemanticModel semanticModel)
        => type.TypeArguments.Length == 1
            && SymbolEqualityComparer.Default.Equals(
                type.ConstructedFrom,
                semanticModel.Compilation.GetTypeByMetadataName("NextORM.Core.Cte`1"));

    /// <summary>Reads the approved <c>Alias.&lt;identifier&gt;</c> argument form.</summary>
    private static bool TryReadAliasArgument(ExpressionSyntax expression, out string alias)
    {
        alias = string.Empty;
        if (expression is MemberAccessExpressionSyntax memberAccess
            && memberAccess.Expression is IdentifierNameSyntax owner
            && string.Equals(owner.Identifier.ValueText, "Alias", StringComparison.Ordinal)
            && memberAccess.Name is IdentifierNameSyntax name)
        {
            alias = name.Identifier.ValueText;
            return true;
        }

        return false;
    }

    private static string Display(ITypeSymbol symbol) => symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    // ---------------------------------------------------------------------------------------------
    // Output: validation, diagnostics and emission.
    // ---------------------------------------------------------------------------------------------

    private static void Execute(SourceProductionContext context, string? assemblyName, ImmutableArray<Candidate?> candidates)
    {
        if (!TryNormalizeNamespace(assemblyName, out var generatedNamespace, out var reason))
        {
            context.ReportDiagnostic(Diagnostic.Create(AssemblyNameNotNormalizable, Location.None, assemblyName ?? "<null>", reason));
            return;
        }

        var diagnostics = new List<Diagnostic>();
        var approved = new List<Candidate>();
        foreach (var candidate in candidates)
        {
            if (candidate is null) continue;
            if (candidate.RootMisuse)
            {
                diagnostics.Add(Diagnostic.Create(WithAliasNotRoot, ToLocation(candidate.Location), candidate.Alias));
                continue;
            }

            if (!candidate.Approved)
            {
                diagnostics.Add(Diagnostic.Create(UnapprovedAliasArgument, ToLocation(candidate.Location)));
                continue;
            }

            approved.Add(candidate);
        }

        if (approved.Count == 0)
        {
            Report(context, diagnostics);
            return;
        }

        // One member per discovered alias name; deterministic order.
        var aliasLocations = new Dictionary<string, AliasLocation>(StringComparer.Ordinal);
        foreach (var candidate in approved)
        {
            if (candidate.Alias.Length == 0) continue;
            if (!aliasLocations.ContainsKey(candidate.Alias)) aliasLocations[candidate.Alias] = candidate.Location;
        }

        var aliasNames = aliasLocations.Keys.OrderBy(static a => a, StringComparer.Ordinal).ToList();
        var suppressedAliases = ValidateAliasMembers(aliasNames, aliasLocations, diagnostics);

        // Distinct chains, keyed by the full ordered schema.
        var chains = new Dictionary<string, ChainModel>(StringComparer.Ordinal);
        foreach (var candidate in approved) chains[ChainKey(candidate.Chain!)] = candidate.Chain!;

        var validChains = new List<ChainModel>();
        foreach (var entry in chains.OrderBy(static kv => kv.Key, StringComparer.Ordinal))
        {
            var chain = entry.Value;
            var usesSuppressedAlias = chain.RootAlias is not null && suppressedAliases.Contains(chain.RootAlias);
            if (!usesSuppressedAlias)
            {
                for (var i = 0; i < chain.Steps.Count; i++)
                {
                    if (chain.Steps[i].Kind == StepKind.Alias && suppressedAliases.Contains(chain.Steps[i].Alias))
                    {
                        usesSuppressedAlias = true;
                        break;
                    }
                }
            }

            if (usesSuppressedAlias) continue;

            // A root alias colliding with a retained ItemN member (for example Alias.Item1) is the same
            // class of collision as for a join alias and is rejected with NORMGEN002.
            if (chain.RootAlias is not null && IsItemAlias(chain.RootAlias, chain.Steps.Count + 1))
            {
                diagnostics.Add(Diagnostic.Create(AliasCollision, ToLocation(aliasLocations[chain.RootAlias]), chain.RootAlias, chain.RootAlias));
                continue;
            }

            // #229: the generated extension signatures name the chain's concrete projected type; an
            // anonymous type has no name, so fail closed instead of emitting uncompilable source.
            if (HasAnonymousChainType(chain))
            {
                var alias = chain.RootAlias ?? FirstAlias(chain) ?? "?";
                var anonymousLocation = chain.RootAlias is not null && aliasLocations.TryGetValue(chain.RootAlias, out var rootLocation)
                    ? rootLocation
                    : FirstAliasLocation(chain);
                diagnostics.Add(Diagnostic.Create(AnonymousChainType, ToLocationOrNone(anonymousLocation), alias));
                continue;
            }

            if (ValidateChain(chain, diagnostics)) validChains.Add(chain);
        }

        var rootAliases = validChains
            .Where(static c => c.RootAlias is not null)
            .Select(static c => c.RootAlias!)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(static a => a, StringComparer.Ordinal)
            .ToList();

        // Collect every used schema (root + prefixes up to the full chain) and every observed transition.
        var schemas = new Dictionary<string, SchemaInfo>(StringComparer.Ordinal);
        var aliasTransitions = new Dictionary<string, AliasTransition>(StringComparer.Ordinal);
        var positionalTransitions = new Dictionary<string, PositionalTransition>(StringComparer.Ordinal);

        foreach (var chain in validChains)
        {
            for (var count = 0; count <= chain.Steps.Count; count++)
            {
                var schema = BuildSchema(chain, count);
                schemas[schema.Suffix] = schema;

                if (count >= chain.Steps.Count) continue;

                var step = chain.Steps[count];
                if (step.Kind == StepKind.Alias)
                {
                    // A correlated APPLY on a bare alias root (one slot, no join) stays out of scope
                    // (#324 designs the after-join receivers only), so it is not emitted.
                    if (IsInferredJoin(step) && !IsCorrelatedCrossJoin(step) && schema.Arity < 2) continue;

                    // Alias extensions carry the concrete entity types in their receiver/return signature
                    // (only TJoin is a method type parameter), so distinct base-type instantiations of the
                    // same base-agnostic schema are distinct methods. A correlated APPLY's element type is
                    // not known at the call site, so that transition is rendered generically instead
                    // (see RenderAliasExtension).
                    var key = ChainKey(chain) + ">>" + count;
                    aliasTransitions[key] = new AliasTransition(schema, step, chain, count);
                }
                else if (schema.HasAlias && (!IsInferredJoin(step) || IsCorrelatedCrossJoin(step)))
                {
                    // Generated positional overloads live on the base-agnostic generic builder and use its
                    // own type parameters, so one method per (schema, operator, conditionlessness) suffices.
                    // A correlated APPLY positional step is emitted for every after-join alias receiver by
                    // AppendTypes (its element type is the method's TJoin), so it is not collected here.
                    var key = schema.Suffix + ">>P:" + step.Operator + ":" + (step.Conditionless ? "1" : "0");
                    if (IsCorrelatedCrossJoin(step)) key += ":correlated";
                    positionalTransitions[key] = new PositionalTransition(schema, step);
                }
            }
        }

        // Root alias (Phase 2): '.WithAlias(Alias.X)' names slot 1 on a plain root. A subsequent
        // positional join carries no marker to select a generated extension, and the inherited
        // EntityBuilder<TEntity>.Join/Apply instance method is applicable, so it must be hidden by a
        // generated 'new' instance method on the root receiver. Unlike a join-anchored positional step,
        // the call site cannot be observed when the receiver is stored in a variable, so the full
        // operator set is emitted for every root alias. This keeps one positional-after-alias mechanism
        // (RenderPositionalMethods) for both an alias step and a root alias.
        foreach (var rootAlias in rootAliases)
        {
            var rootChain = new ChainModel(string.Empty, rootAlias, EquatableArray<ChainStep>.Empty);
            var rootSchema = BuildSchema(rootChain, 0);
            schemas[rootSchema.Suffix] = rootSchema;

            foreach (var operation in JoinOperatorOrder)
            {
                var conditionless = ConditionlessOperators.Contains(operation);
                var step = new ChainStep(StepKind.Positional, string.Empty, string.Empty, operation, conditionless, JoinSourceKind.Builder, false, 2, default);
                var nextSchema = BuildSchema(Append(rootChain, step), 1);
                schemas[nextSchema.Suffix] = nextSchema;

                var key = rootSchema.Suffix + ">>P:" + operation + ":" + (conditionless ? "1" : "0");
                if (!positionalTransitions.ContainsKey(key))
                    positionalTransitions[key] = new PositionalTransition(rootSchema, step);
            }
        }

        var emitter = new StringBuilder();
        GeneratedCodeEmitter.AppendBanner(emitter);
        emitter.AppendLine("#nullable disable");
        emitter.AppendLine("#pragma warning disable CS1591");
        emitter.AppendLine("namespace " + generatedNamespace);
        emitter.AppendLine("{");

        AppendAliasMarker(emitter, generatedNamespace, aliasNames.Where(alias => !suppressedAliases.Contains(alias)).ToList());
        AppendTypes(emitter, generatedNamespace, schemas, positionalTransitions);
        AppendExtensions(emitter, generatedNamespace, aliasTransitions, rootAliases, diagnostics);

        emitter.AppendLine("}");
        context.AddSource("JoinAlias.g.cs", SourceText.From(emitter.ToString(), Encoding.UTF8));
        Report(context, diagnostics);
    }

    /// <summary>Builds the schema (suffix, arity and alias members) for the root plus the first <paramref name="count"/> steps.</summary>
    private static SchemaInfo BuildSchema(ChainModel chain, int count)
    {
        var tokens = new List<string>(count + 1);
        tokens.Add(chain.RootAlias is null ? "P1" : "A1_" + chain.RootAlias);

        var members = ImmutableArray.CreateBuilder<AliasMember>();
        if (chain.RootAlias is not null) members.Add(new AliasMember(chain.RootAlias, 1));

        for (var i = 0; i < count; i++)
        {
            var step = chain.Steps[i];

            // Defect A: the suffix and member slot come from the step's absolute slot (root is slot 1,
            // first joined source is slot 2), never from the loop index, so the emitted surface and the
            // runtime JoinSlot attribute resolve the same ordinal.
            var slot = step.Slot;
            if (step.Kind == StepKind.Alias)
            {
                tokens.Add("A" + slot + "_" + step.Alias);
                members.Add(new AliasMember(step.Alias, slot));
            }
            else
            {
                tokens.Add("P" + slot);
            }
        }

        var suffix = string.Join("_", tokens);
        return new SchemaInfo(suffix, count + 1, chain.RootAlias is not null || members.Count > 0, members.ToImmutable());
    }

    /// <summary>
    /// Validates the single generated <c>Alias</c> class: every name must be a valid identifier under
    /// the escaping policy and must not collide with another member generated in that class. Returns the
    /// set of aliases that must not be emitted.
    /// </summary>
    private static HashSet<string> ValidateAliasMembers(
        List<string> aliasNames,
        Dictionary<string, AliasLocation> aliasLocations,
        List<Diagnostic> diagnostics)
    {
        var suppressed = new HashSet<string>(StringComparer.Ordinal);
        var memberOwners = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var alias in aliasNames)
        {
            if (!IsAliasIdentifierValid(alias))
            {
                diagnostics.Add(Diagnostic.Create(InvalidAliasIdentifier, ToLocation(aliasLocations[alias]), alias));
                suppressed.Add(alias);
                continue;
            }

            if (string.Equals(alias, "Alias", StringComparison.Ordinal))
            {
                diagnostics.Add(Diagnostic.Create(AliasCollision, ToLocation(aliasLocations[alias]), alias, "Alias"));
                suppressed.Add(alias);
                continue;
            }

            var collidingMember = FindCollision(memberOwners, alias);
            if (collidingMember is not null)
            {
                diagnostics.Add(Diagnostic.Create(AliasCollision, ToLocation(aliasLocations[alias]), alias, collidingMember));
                suppressed.Add(alias);
                continue;
            }

            memberOwners[alias] = alias;
            memberOwners[alias + "Marker"] = alias;
        }

        return suppressed;
    }

    private static string? FindCollision(Dictionary<string, string> memberOwners, string alias)
    {
        if (memberOwners.ContainsKey(alias)) return alias;
        var marker = alias + "Marker";
        if (memberOwners.ContainsKey(marker)) return marker;
        return null;
    }

    /// <summary>
    /// Escaping policy: an alias must be a valid C# identifier and must not contain '_' (reserved for
    /// composing generated type names). Reserved keywords are legal and emitted with an '@' escape.
    /// </summary>
    private static bool IsAliasIdentifierValid(string alias)
    {
        if (alias.Length == 0) return false;
        if (alias.IndexOf('_') >= 0) return false;
        return SyntaxFacts.IsValidIdentifier(alias) || SyntaxFacts.GetKeywordKind(alias) != SyntaxKind.None;
    }

    /// <summary>Validates one chain; returns true when it can be emitted.</summary>
    private static bool ValidateChain(ChainModel chain, List<Diagnostic> diagnostics)
    {
        var steps = chain.Steps;
        var arity = steps.Count + 1;
        var valid = true;

        if (arity > MaxSlots)
        {
            diagnostics.Add(Diagnostic.Create(ArityExceeded, ToLocation(steps[steps.Count - 1].Location), arity));
            valid = false;
        }

        for (var i = 0; i < steps.Count; i++)
        {
            if (steps[i].Kind != StepKind.Alias) continue;
            var alias = steps[i].Alias;

            if (IsItemAlias(alias, arity))
            {
                diagnostics.Add(Diagnostic.Create(AliasCollision, ToLocation(steps[i].Location), alias, alias));
                valid = false;
            }

            if (chain.RootAlias is not null && string.Equals(chain.RootAlias, alias, StringComparison.Ordinal))
            {
                diagnostics.Add(Diagnostic.Create(DuplicateAlias, ToLocation(steps[i].Location), alias));
                valid = false;
            }

            for (var j = 0; j < i; j++)
            {
                if (steps[j].Kind != StepKind.Alias) continue;
                if (string.Equals(steps[j].Alias, alias, StringComparison.Ordinal))
                {
                    diagnostics.Add(Diagnostic.Create(DuplicateAlias, ToLocation(steps[i].Location), alias));
                    valid = false;
                    break;
                }
            }
        }

        return valid;
    }

    private static bool IsItemAlias(string alias, int arity)
    {
        if (!alias.StartsWith("Item", StringComparison.Ordinal)) return false;
        var digits = alias.Substring("Item".Length);
        if (digits.Length == 0) return false;
        for (var i = 0; i < digits.Length; i++)
        {
            if (digits[i] < '0' || digits[i] > '9') return false;
        }

        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var position)
            && position >= 1 && position <= arity;
    }

    /// <summary>
    /// True when the chain renders an anonymous projected type concretely (#229): the root, or any joined
    /// step except the last. The last step's joined type is emitted as the method's own <c>TJoin</c>, so an
    /// anonymous tail is safe (and intentionally supported).
    /// </summary>
    private static bool HasAnonymousChainType(ChainModel chain)
    {
        if (IsAnonymousDisplay(chain.BaseType)) return true;

        for (var i = 0; i < chain.Steps.Count - 1; i++)
        {
            if (IsAnonymousDisplay(chain.Steps[i].JoinedType)) return true;
        }

        return false;
    }

    private static bool IsAnonymousDisplay(string type)
        => type.Contains("<anonymous type:", StringComparison.Ordinal);

    private static string? FirstAlias(ChainModel chain)
    {
        for (var i = 0; i < chain.Steps.Count; i++)
        {
            if (chain.Steps[i].Kind == StepKind.Alias) return chain.Steps[i].Alias;
        }

        return null;
    }

    private static AliasLocation FirstAliasLocation(ChainModel chain)
    {
        for (var i = 0; i < chain.Steps.Count; i++)
        {
            if (chain.Steps[i].Kind == StepKind.Alias) return chain.Steps[i].Location;
        }

        return default;
    }

    private static Location ToLocationOrNone(AliasLocation location)
        => location.FilePath is null ? Location.None : ToLocation(location);

    private static void AppendAliasMarker(StringBuilder emitter, string generatedNamespace, List<string> aliases)
    {
        GeneratedCodeEmitter.AppendMarkers(emitter, "    ", hideFromIntelliSense: false);
        emitter.AppendLine("    public static class Alias");
        emitter.AppendLine("    {");

        foreach (var alias in aliases)
        {
            GeneratedCodeEmitter.AppendMarkers(emitter, "        ", hideFromIntelliSense: true);
            emitter.AppendLine("        public sealed class " + alias + "Marker { }");
        }

        foreach (var alias in aliases)
        {
            emitter.AppendLine("        public static " + alias + "Marker " + Escape(alias) + " { get; } = new " + alias + "Marker();");
        }

        emitter.AppendLine("    }");
    }

    private static void AppendTypes(
        StringBuilder emitter,
        string generatedNamespace,
        Dictionary<string, SchemaInfo> schemas,
        Dictionary<string, PositionalTransition> positionalTransitions)
    {
        var byReceiver = positionalTransitions.Values
            .GroupBy(static transition => transition.Receiver.Suffix, StringComparer.Ordinal)
            .ToDictionary(static group => group.Key, static group => group.OrderBy(static t => t.Step.Operator, StringComparer.Ordinal).ToList(), StringComparer.Ordinal);

        foreach (var schema in schemas.Values.Where(static s => s.HasAlias).OrderBy(static s => s.Suffix, StringComparer.Ordinal))
        {
            var typeParameters = TypeParameters(schema.Arity);
            var projection = generatedNamespace + ".AliasProjection_" + schema.Suffix + "<" + typeParameters + ">";
            var builder = generatedNamespace + ".AliasJoin_" + schema.Suffix + "<" + typeParameters + ">";

            // The projection/builder pair is the receiver of documented fluent steps, so it stays
            // browsable; only the marker classes below are pure implementation detail.
            GeneratedCodeEmitter.AppendMarkers(emitter, "    ", hideFromIntelliSense: false);
            emitter.AppendLine("    public class AliasProjection_" + schema.Suffix + "<" + typeParameters + "> : global::NextORM.Core.Projection<" + typeParameters + ">");
            emitter.AppendLine("    {");
            foreach (var member in schema.AliasMembers)
            {
                emitter.AppendLine("        [global::NextORM.Core.JoinSlot(" + member.Slot + ")]");
                emitter.AppendLine("        public T" + member.Slot + " " + Escape(member.Name) + " => throw new global::System.NotSupportedException();");
            }

            emitter.AppendLine("    }");
            emitter.AppendLine();

            GeneratedCodeEmitter.AppendMarkers(emitter, "    ", hideFromIntelliSense: false);
            emitter.AppendLine("    public class AliasJoin_" + schema.Suffix + "<" + typeParameters + "> : global::NextORM.Core.EntityBuilder<" + projection + ">");
            emitter.AppendLine("    {");
            emitter.AppendLine("        public AliasJoin_" + schema.Suffix + "(global::NextORM.Core.IDataContext dataProvider) : base(dataProvider) { }");

            if (byReceiver.TryGetValue(schema.Suffix, out var transitions))
            {
                foreach (var transition in transitions)
                {
                    RenderPositionalMethods(emitter, generatedNamespace, transition);
                }
            }

            // #324: an after-join alias receiver also needs the correlated APPLY transitions of the core
            // flat surface — the inherited single-entity member would nest the alias projection as the
            // result's first item. They are instance `new` methods (an extension cannot shadow an
            // applicable instance member), take the same alias-projection lambda, carry the optional
            // options of the positional form and no marker. Emitted whenever the continuation schema
            // exists, which any discovered call site creates, so the generated type set stays a function
            // of the chains actually used.
            if (schema.HasAlias && schema.Arity is >= 2 and < MaxSlots
                && schemas.ContainsKey(schema.Suffix + "_P" + (schema.Arity + 1).ToString(CultureInfo.InvariantCulture)))
            {
                foreach (var operation in CorrelatedApplyOperators)
                {
                    RenderCorrelatedPositionalMethods(emitter, generatedNamespace, schema, operation);
                }
            }

            emitter.AppendLine("    }");
            emitter.AppendLine();
        }
    }

    /// <summary>
    /// Renders the generated <c>new</c> instance overloads that extend an alias receiver with one
    /// positional slot. Both the <c>EntityBuilder&lt;TJoin&gt;</c> and the <c>Cte&lt;TJoin&gt;</c> source
    /// shapes are emitted so the generated overloads hide the inherited positional overloads of the
    /// same signature and every mixed chain routes through the <c>JoinAlias</c> seam.
    /// </summary>
    private static void RenderPositionalMethods(StringBuilder emitter, string generatedNamespace, PositionalTransition transition)
    {
        var schema = transition.Receiver;
        var step = transition.Step;
        if (IsCorrelatedCrossJoin(step))
        {
            RenderCorrelatedPositionalMethods(emitter, generatedNamespace, schema, step.Operator);
            return;
        }

        var receiverTypeParameters = TypeParameters(schema.Arity);
        var receiverProjection = generatedNamespace + ".AliasProjection_" + schema.Suffix + "<" + receiverTypeParameters + ">";

        var nextSuffix = schema.Suffix + "_P" + (schema.Arity + 1);
        var nextTypeParameters = receiverTypeParameters + ", TJoin";
        var returnType = generatedNamespace + ".AliasJoin_" + nextSuffix + "<" + nextTypeParameters + ">";
        var projectionType = generatedNamespace + ".AliasProjection_" + nextSuffix + "<" + nextTypeParameters + ">";
        var conditionType = "global::System.Linq.Expressions.Expression<global::System.Func<" + receiverProjection + ", TJoin, bool>>";
        var joinType = "global::NextORM.Core.JoinType." + JoinTypeName(step.Operator);
        var conditionless = step.Conditionless;

        // EntityBuilder<TJoin> source (with the optional-options overload for the conditionless operators).
        emitter.AppendLine("        public new " + returnType + " " + step.Operator + "<TJoin>(");
        emitter.AppendLine("            global::NextORM.Core.EntityBuilder<TJoin> _,");
        if (!conditionless) emitter.AppendLine("            " + conditionType + " condition,");
        emitter.AppendLine("            global::System.Action<global::NextORM.Core.JoinOptions> options = null)");
        emitter.AppendLine("            => JoinAlias<" + returnType + ", " + projectionType + ", TJoin>(");
        emitter.AppendLine("                static dc => new " + returnType + "(dc),");
        emitter.AppendLine("                _,");
        if (!conditionless) emitter.AppendLine("                condition,");
        emitter.AppendLine("                " + joinType + ", options);");

        // Cte<TJoin> source. The parameterless-options form is emitted separately so it also hides the
        // inherited one-argument CTE overload.
        if (conditionless)
        {
            emitter.AppendLine("        public new " + returnType + " " + step.Operator + "<TJoin>(");
            emitter.AppendLine("            global::NextORM.Core.Cte<TJoin> cte)");
            emitter.AppendLine("            => JoinAlias<" + returnType + ", " + projectionType + ", TJoin>(");
            emitter.AppendLine("                static dc => new " + returnType + "(dc),");
            emitter.AppendLine("                cte,");
            emitter.AppendLine("                " + joinType + ", null);");
        }

        emitter.AppendLine("        public new " + returnType + " " + step.Operator + "<TJoin>(");
        emitter.AppendLine("            global::NextORM.Core.Cte<TJoin> cte,");
        if (!conditionless) emitter.AppendLine("            " + conditionType + " condition,");
        emitter.AppendLine("            global::System.Action<global::NextORM.Core.JoinOptions> options = null)");
        emitter.AppendLine("            => JoinAlias<" + returnType + ", " + projectionType + ", TJoin>(");
        emitter.AppendLine("                static dc => new " + returnType + "(dc),");
        emitter.AppendLine("                cte,");
        if (!conditionless) emitter.AppendLine("                condition,");
        emitter.AppendLine("                " + joinType + ", options);");
    }

    /// <summary>
    /// Adds one positional slot to an aliased projection from a correlated source. APPLY hides the
    /// inherited methods and keeps their options; SQLite CROSS JOIN takes only the TVF factory.
    /// </summary>
    private static void RenderCorrelatedPositionalMethods(
        StringBuilder emitter,
        string generatedNamespace,
        SchemaInfo schema,
        string operation)
    {
        var receiverTypeParameters = TypeParameters(schema.Arity);
        var receiverProjection = generatedNamespace + ".AliasProjection_" + schema.Suffix + "<" + receiverTypeParameters + ">";

        var nextSuffix = schema.Suffix + "_P" + (schema.Arity + 1);
        var returnTypeParameters = receiverTypeParameters + ", TJoin";
        var returnType = generatedNamespace + ".AliasJoin_" + nextSuffix + "<" + returnTypeParameters + ">";
        var projectionType = generatedNamespace + ".AliasProjection_" + nextSuffix + "<" + returnTypeParameters + ">";
        var joinType = "global::NextORM.Core.JoinType." + JoinTypeName(operation);

        var crossJoin = operation == "CrossJoin";
        foreach (var sourceType in CorrelatedSourceTypes(crossJoin))
        {
            emitter.AppendLine("        public " + (crossJoin ? "" : "new ") + returnType + " " + operation + "<TJoin>(");
            emitter.Append("            global::System.Linq.Expressions.Expression<global::System.Func<" + receiverProjection + ", " + sourceType + ">> source");
            emitter.AppendLine(crossJoin ? ")" : ",");
            if (!crossJoin)
                emitter.AppendLine("            global::System.Action<global::NextORM.Core.JoinOptions> options = null)");
            emitter.AppendLine("            => JoinAlias<" + returnType + ", " + projectionType + ", TJoin>(");
            emitter.AppendLine("                static dc => new " + returnType + "(dc),");
            emitter.AppendLine("                source,");
            emitter.AppendLine("                " + joinType + (crossJoin ? ");" : ", options);"));
        }
    }

    private static IEnumerable<string> CorrelatedSourceTypes(bool crossJoin)
    {
        yield return "global::NextORM.Core.EntityBuilder<TJoin>";
        if (!crossJoin) yield return "global::NextORM.Core.QueryCommand<TJoin>";
    }

    private static void AppendExtensions(
        StringBuilder emitter,
        string generatedNamespace,
        Dictionary<string, AliasTransition> aliasTransitions,
        List<string> rootAliases,
        List<Diagnostic> diagnostics)
    {
        // #159 C1: two distinct chains can legitimately emit the same extension method when they differ
        // only in an intermediate step's source kind. Render every method in full, collapse the
        // byte-identical duplicates to one, and reject a same-signature/different-body pair instead of
        // silently masking a chain-specific difference (the issue #206 class of divergence).
        var seenSignatures = new Dictionary<string, string>(StringComparer.Ordinal);
        var methods = new List<string>();

        foreach (var transition in aliasTransitions.Values.OrderBy(static t => t.Receiver.Suffix, StringComparer.Ordinal).ThenBy(static t => t.Step.Alias, StringComparer.Ordinal))
        {
            var rendered = new StringBuilder();
            var signature = RenderAliasExtension(rendered, generatedNamespace, transition);
            var method = rendered.ToString();

            if (seenSignatures.TryGetValue(signature, out var existing))
            {
                if (!string.Equals(existing, method, StringComparison.Ordinal))
                {
                    diagnostics.Add(Diagnostic.Create(AliasExtensionCollision, Location.None, signature));
                }

                continue;
            }

            seenSignatures[signature] = method;
            methods.Add(method);
        }

        // Root aliases share the same builder and runtime AliasRoot seam for builder and repository sources.
        foreach (var rootAlias in rootAliases)
        {
            var rendered = new StringBuilder();
            var signature = RenderWithAliasExtension(rendered, generatedNamespace, rootAlias);
            if (seenSignatures.ContainsKey(signature)) continue;
            var method = rendered.ToString();
            seenSignatures[signature] = method;
            methods.Add(method);
        }

        GeneratedCodeEmitter.AppendMarkers(emitter, "    ", hideFromIntelliSense: false);
        emitter.AppendLine("    public static class JoinAliasExtensions");
        emitter.AppendLine("    {");

        foreach (var method in methods) emitter.Append(method);

        emitter.AppendLine("    }");
    }

    /// <summary>
    /// Renders the generic root-alias extension <c>WithAlias&lt;T&gt;(this EntityBuilder&lt;T&gt;, Alias.XMarker)</c>
    /// and its repository overload. Both use the core <c>AliasRoot</c> seam to preserve source state
    /// and enforce the in-memory and root-only guards.
    /// </summary>
    private static string RenderWithAliasExtension(StringBuilder emitter, string generatedNamespace, string alias)
    {
        var builderType = generatedNamespace + ".AliasJoin_A1_" + alias + "<T>";
        var projectionType = generatedNamespace + ".AliasProjection_A1_" + alias + "<T>";
        var markerType = generatedNamespace + ".Alias." + alias + "Marker";

        emitter.AppendLine("        public static " + builderType + " WithAlias<T>(");
        emitter.AppendLine("            this global::NextORM.Core.EntityBuilder<T> self,");
        emitter.AppendLine("            " + markerType + " marker)");
        emitter.AppendLine("        {");
        emitter.AppendLine("            global::System.ArgumentNullException.ThrowIfNull(self);");
        emitter.AppendLine("            global::System.ArgumentNullException.ThrowIfNull(marker);");
        emitter.AppendLine("            return self.AliasRoot<" + builderType + ", " + projectionType + ">(");
        emitter.AppendLine("                static dc => new " + builderType + "(dc));");
        emitter.AppendLine("        }");

        emitter.AppendLine("        public static " + builderType + " WithAlias<T>(");
        emitter.AppendLine("            this global::NextORM.Core.IRepository<T> self,");
        emitter.AppendLine("            " + markerType + " marker)");
        emitter.AppendLine("        {");
        emitter.AppendLine("            global::System.ArgumentNullException.ThrowIfNull(self);");
        emitter.AppendLine("            global::System.ArgumentNullException.ThrowIfNull(marker);");
        emitter.AppendLine("            return WithAlias(self.Query(), marker);");
        emitter.AppendLine("        }");

        return "WithAlias<T>(" + markerType + ") -> " + builderType;
    }

    /// <summary>
    /// Renders one alias extension method into <paramref name="emitter"/> and returns its C# signature.
    /// The receiver is the accumulated schema: it is a core <c>EntityBuilder&lt;T&gt;</c> (no positional
    /// prefix), a core <c>JoinedEntityBuilder&lt;T1..Tn&gt;</c> (an unaliased positional prefix), or the
    /// generated <c>AliasJoin_*</c> builder for a prefix that already carries an alias.
    /// </summary>
    private static string RenderAliasExtension(StringBuilder emitter, string generatedNamespace, AliasTransition transition)
    {
        var schema = transition.Receiver;
        var chain = transition.Chain;
        var count = transition.Count;
        var step = transition.Step;

        // A slot from a correlated lambda may not have a type until the generated overload binds.
        // Use the receiver's generic parameters for the whole prefix in that case.
        string receiverType;
        string conditionArgumentType;
        var genericReceiver = HasInferredJoin(chain, count);
        string receiverArguments;
        if (genericReceiver)
        {
            receiverArguments = TypeParameters(schema.Arity);
        }
        else
        {
            var concreteArguments = new List<string> { chain.BaseType };
            for (var i = 0; i < count; i++) concreteArguments.Add(chain.Steps[i].JoinedType);
            receiverArguments = string.Join(", ", concreteArguments);
        }
        var methodTypeParameters = genericReceiver ? receiverArguments + ", TJoin" : "TJoin";

        if (schema.HasAlias)
        {
            receiverType = generatedNamespace + ".AliasJoin_" + schema.Suffix + "<" + receiverArguments + ">";
            conditionArgumentType = generatedNamespace + ".AliasProjection_" + schema.Suffix + "<" + receiverArguments + ">";
        }
        else if (count == 0)
        {
            receiverType = "global::NextORM.Core.EntityBuilder<" + receiverArguments + ">";
            conditionArgumentType = receiverArguments;
        }
        else
        {
            receiverType = "global::NextORM.Core.JoinedEntityBuilder<" + receiverArguments + ">";
            conditionArgumentType = "global::NextORM.Core.Projection<" + receiverArguments + ">";
        }

        var nextSchema = BuildSchema(chain, count + 1);
        var returnArgumentsText = receiverArguments + ", TJoin";
        var returnType = generatedNamespace + ".AliasJoin_" + nextSchema.Suffix + "<" + returnArgumentsText + ">";
        var projectionType = generatedNamespace + ".AliasProjection_" + nextSchema.Suffix + "<" + returnArgumentsText + ">";
        var markerType = generatedNamespace + ".Alias." + step.Alias + "Marker";
        var joinType = "global::NextORM.Core.JoinType." + JoinTypeName(step.Operator);
        var (sourceParameterType, sourceParameterName) = step.SourceKind switch
        {
            JoinSourceKind.Cte => ("global::NextORM.Core.Cte<TJoin>", "cte"),
            JoinSourceKind.Repository => ("global::NextORM.Core.IRepository<TJoin>", "source"),
            _ => ("global::NextORM.Core.EntityBuilder<TJoin>", "_")
        };
        var conditionParameterType = "global::System.Linq.Expressions.Expression<global::System.Func<"
            + conditionArgumentType + ", TJoin, bool>>";
        var optionsParameterType = "global::System.Action<global::NextORM.Core.JoinOptions>";

        if (IsInferredJoin(step))
        {
            var crossJoin = IsCorrelatedCrossJoin(step);
            foreach (var sourceType in CorrelatedSourceTypes(crossJoin))
            {
                emitter.AppendLine("        public static " + returnType + " " + step.Operator + "<" + methodTypeParameters + ">(");
                emitter.AppendLine("            this " + receiverType + " self,");
                emitter.AppendLine("            global::System.Linq.Expressions.Expression<global::System.Func<" + conditionArgumentType + ", " + sourceType + ">> source,");
                emitter.AppendLine("            " + markerType + " marker)");
                emitter.AppendLine("            => self.JoinAlias<" + returnType + ", " + projectionType + ", TJoin>(");
                emitter.AppendLine("                static dc => new " + returnType + "(dc),");
                emitter.AppendLine("                source,");
                emitter.AppendLine("                " + joinType + ");");
            }

            return step.Operator + "<" + methodTypeParameters + ">(" + receiverType + ", "
                + "Expression<Func<" + conditionArgumentType + ", "
                + (crossJoin ? "EntityBuilder<TJoin>" : "EntityBuilder<TJoin>|QueryCommand<TJoin>") + ">>, "
                + markerType + ") -> " + returnType;
        }

        if (step.SourceLess)
        {
            // #322: the source-less form. The implicit source is created inside the core JoinAlias seam,
            // so the generated surface takes no source argument at all and the optional join options
            // follow the marker (`marker, Action<JoinOptions> options = null`). The generated file is
            // emitted under `#nullable disable`, so the optional default is written without a `?`
            // annotation: the annotation is metadata-only and would raise CS8632 here.
            emitter.AppendLine("        public static " + returnType + " " + step.Operator + "<" + methodTypeParameters + ">(");
            emitter.AppendLine("            this " + receiverType + " self,");
            emitter.AppendLine("            " + conditionParameterType + " condition,");
            emitter.AppendLine("            " + markerType + " marker,");
            emitter.AppendLine("            " + optionsParameterType + " options = null)");
            emitter.AppendLine("            => self.JoinAlias<" + returnType + ", " + projectionType + ", TJoin>(");
            emitter.AppendLine("                static dc => new " + returnType + "(dc),");
            emitter.AppendLine("                condition,");
            emitter.AppendLine("                " + joinType + ", options);");

            return step.Operator + "<" + methodTypeParameters + ">(" + receiverType + ", " + conditionParameterType + ", "
                + markerType + ", " + optionsParameterType + ") -> " + returnType;
        }

        emitter.AppendLine("        public static " + returnType + " " + step.Operator + "<" + methodTypeParameters + ">(");
        emitter.AppendLine("            this " + receiverType + " self,");
        emitter.AppendLine("            " + sourceParameterType + " " + sourceParameterName + ",");

        if (!step.Conditionless)
        {
            emitter.AppendLine("            " + conditionParameterType + " condition,");
        }

        emitter.AppendLine("            " + markerType + " marker)");
        if (step.SourceKind == JoinSourceKind.Repository)
        {
            emitter.AppendLine("            => global::NextORM.Core.RepositoryExtensions.JoinAlias<"
                + conditionArgumentType + ", " + returnType + ", " + projectionType + ", TJoin>(");
            emitter.AppendLine("                self,");
        }
        else
        {
            emitter.AppendLine("            => self.JoinAlias<" + returnType + ", " + projectionType + ", TJoin>(");
        }
        emitter.AppendLine("                static dc => new " + returnType + "(dc),");
        emitter.AppendLine("                " + sourceParameterName + ",");
        if (!step.Conditionless)
        {
            emitter.AppendLine("                condition,");
        }

        emitter.AppendLine("                " + joinType + ");");

        return step.Operator + "<" + methodTypeParameters + ">(" + receiverType + ", " + sourceParameterType + ", "
            + (step.Conditionless ? string.Empty : conditionParameterType + ", ")
            + markerType + ") -> " + returnType;
    }

    /// <summary>Operator-to-<c>NextORM.Core.JoinType</c> mapping for the seven projection operators.</summary>
    private static string JoinTypeName(string operation) => operation switch
    {
        "Join" => "Inner",
        "LeftJoin" => "Left",
        "RightJoin" => "Right",
        "FullJoin" => "Full",
        "CrossJoin" => "Cross",
        "CrossApply" => "CrossApply",
        "OuterApply" => "OuterApply",
        _ => "Inner"
    };

    private static string TypeParameters(int arity) => string.Join(", ", Enumerable.Range(1, arity).Select(static i => "T" + i));

    private static string Escape(string alias)
        => SyntaxFacts.GetKeywordKind(alias) != SyntaxKind.None ? "@" + alias : alias;

    private static string ChainKey(ChainModel chain)
    {
        // Defect A identity: the ordered schema is keyed by absolute slot, kind, operator, name,
        // joined type and source kind. Two chains that agree on every step but assigned it a
        // different absolute slot stay distinct, so ordinal resolution cannot silently collide.
        var builder = new StringBuilder(chain.BaseType);
        builder.Append("::").Append(chain.RootAlias ?? string.Empty);
        for (var i = 0; i < chain.Steps.Count; i++)
        {
            var step = chain.Steps[i];
            builder.Append('|').Append(step.Slot).Append(':').Append(step.Operator).Append(':').Append(step.Kind == StepKind.Alias ? "A" : "P").Append(':').Append(step.Alias).Append(':').Append(step.JoinedType).Append(':').Append(step.SourceKind).Append(step.SourceLess ? 's' : 'x');
        }

        return builder.ToString();
    }

    /// <summary>
    /// Normalizes the consumer assembly name to a single C# namespace segment: every character that is
    /// not a letter, digit or '_' becomes '_', a leading digit is prefixed with '_' and a reserved
    /// keyword is prefixed with '_'.
    /// </summary>
    private static bool TryNormalizeNamespace(string? assemblyName, out string generatedNamespace, out string reason)
    {
        generatedNamespace = string.Empty;
        reason = string.Empty;

        if (assemblyName is null || assemblyName.Trim().Length == 0)
        {
            reason = "assembly name is empty";
            return false;
        }

        var builder = new StringBuilder(assemblyName.Length);
        foreach (var ch in assemblyName)
        {
            var usable = ch == '_' || (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9');
            builder.Append(usable ? ch : '_');
        }

        if (builder.Length == 0)
        {
            reason = "assembly name has no usable characters";
            return false;
        }

        if (builder[0] >= '0' && builder[0] <= '9') builder.Insert(0, '_');
        var segment = builder.ToString();
        if (SyntaxFacts.GetKeywordKind(segment) != SyntaxKind.None) segment = "_" + segment;

        generatedNamespace = GeneratedNamespaceRoot + "." + segment;
        return true;
    }

    private static AliasLocation ToAliasLocation(Location location)
    {
        var lineSpan = location.GetLineSpan();
        return new AliasLocation(location.SourceTree?.FilePath ?? string.Empty, location.SourceSpan, lineSpan.Span);
    }

    private static Location ToLocation(AliasLocation location)
        => Location.Create(location.FilePath, location.Span, location.LineSpan);

    private static void Report(SourceProductionContext context, List<Diagnostic> diagnostics)
    {
        foreach (var diagnostic in diagnostics) context.ReportDiagnostic(diagnostic);
    }

    // ---------------------------------------------------------------------------------------------
    // Value-equatable models (strings, spans and primitives only: safe for incremental caching).
    // ---------------------------------------------------------------------------------------------

    private enum StepKind
    {
        Positional,
        Alias
    }

    private enum JoinSourceKind
    {
        Builder,
        Cte,
        Repository
    }

    private readonly record struct AliasLocation(string FilePath, TextSpan Span, LinePositionSpan LineSpan);

    /// <summary>
    /// One step of a slot chain. <see cref="Slot"/> is the absolute 1-based slot the step occupies
    /// (the root is slot 1, so a step recorded here is always slot 2 or higher); it is part of the
    /// chain identity so generator and runtime resolve ordinals against the same explicit model.
    /// <see cref="SourceLess"/> marks the #322 form: the joined source is implicit, so the generated
    /// extension takes the marker (and optional options) without a source argument.
    /// </summary>
    private sealed record ChainStep(StepKind Kind, string Alias, string JoinedType, string Operator, bool Conditionless, JoinSourceKind SourceKind, bool SourceLess, int Slot, AliasLocation Location);

    /// <summary>
    /// One ordered slot chain: slot 1 is the base entity (optionally named by <see cref="RootAlias"/>);
    /// each step is a positional or alias slot. The scheme is a single model for mixing both kinds.
    /// </summary>
    private sealed record ChainModel(string BaseType, string? RootAlias, EquatableArray<ChainStep> Steps)
    {
        public bool HasAlias
        {
            get
            {
                if (RootAlias is not null) return true;
                for (var i = 0; i < Steps.Count; i++)
                {
                    if (Steps[i].Kind == StepKind.Alias) return true;
                }

                return false;
            }
        }
    }

    /// <summary>An emitted generated type: its slot suffix, arity and alias members (name + 1-based slot).</summary>
    private sealed record SchemaInfo(string Suffix, int Arity, bool HasAlias, ImmutableArray<AliasMember> AliasMembers);

    private sealed record AliasMember(string Name, int Slot);

    private sealed record AliasTransition(SchemaInfo Receiver, ChainStep Step, ChainModel Chain, int Count);

    private sealed record PositionalTransition(SchemaInfo Receiver, ChainStep Step);

    private sealed record Candidate(bool Approved, string Alias, ChainModel? Chain, AliasLocation Location, bool RootMisuse = false);

    /// <summary>Immutable array wrapper with structural equality (ImmutableArray uses reference equality).</summary>
    private readonly struct EquatableArray<T> : IEquatable<EquatableArray<T>>
        where T : class, IEquatable<T>
    {
        public static readonly EquatableArray<T> Empty = new(Array.Empty<T>());

        private readonly T[] _items;

        public EquatableArray(T[] items) => _items = items;

        public int Count => _items.Length;

        public T this[int index] => _items[index];

        public bool Equals(EquatableArray<T> other)
        {
            if (_items.Length != other._items.Length) return false;
            for (var i = 0; i < _items.Length; i++)
            {
                if (!_items[i].Equals(other._items[i])) return false;
            }

            return true;
        }

        public override bool Equals(object? obj) => obj is EquatableArray<T> other && Equals(other);

        public override int GetHashCode()
        {
            var hash = 17;
            for (var i = 0; i < _items.Length; i++) hash = (hash * 31) + _items[i].GetHashCode();
            return hash;
        }
    }
}
