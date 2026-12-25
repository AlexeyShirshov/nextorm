using System.Linq.Expressions;
using System.Reflection;
using System.Text;

namespace NextORM.Core;

/// <summary>
/// Resolves navigation operands during lowering. One preparation owns the alias registry;
/// resolving a member never starts another traversal of its enclosing clause.
/// </summary>
/// <remarks>
/// <para>
/// Occurrence identity (#148-B R2.2): each injected join carries its joined parameter on
/// <see cref="JoinExpression.SourceParameter"/>, and the columns provider binds aliases by that
/// parameter's reference identity, never by CLR type alone. The same path (root + navigation member
/// sequence, within one command's lexical scope) is reused; a self-reference, a second reference path
/// to the same type and a navigation to a type already exposed by a user join each get their own
/// occurrence and their own alias.
/// </para>
/// <para>
/// Fail-closed: collection navigations (one-to-many / many-to-many) as reference hops throw
/// <see cref="NotSupportedException"/> instead of emitting ambiguous or wrong SQL. Whole-reference
/// materialization, InMemory lowering and collection terminals are later units.
/// </para>
/// </remarks>
internal static class NavigationExpansion
{
    internal static ExpansionState? Begin(QueryCommand cmd, Type srcType)
    {
        // An untyped raw source (TableAlias) has no mapped entity to navigate from.
        if (srcType == typeof(TableAlias))
            return null;

        // #148-B D6: the in-memory provider cannot materialize the SQL LEFT JOINs this pass injects.
        // It resolves declared navigations to metadata-based correlated subqueries at
        // expression-compilation time instead (CorrelatedQueryExpressionVisitor ->
        // InMemoryCorrelatedSubqueryRewriter). The collection terminals and the adapter are left
        // untouched here either way, so only the reference rewrite differs.
        if (cmd.DataContext is InMemoryDataContext)
            return null;

        // Skip the alias registry only for a known, relationship-free source.
        if (DataContextCache.Metadata.TryGetValue(srcType, out var knownMetadata)
            && !string.IsNullOrEmpty(knownMetadata.TableName)
            && knownMetadata.Relationships.Count == 0)
        {
            return null;
        }

        return new ExpansionState(cmd, srcType);
    }

    /// <summary>
    /// Injects the dialect's query-local outer-join null settings for a query that needs real SQL nulls
    /// on the unmatched side of an outer join (#148-B A4/D1-Q3). Required by a reference-navigation
    /// query (a rewritten implicit navigation) and by a denormalized pair command (<c>JoinInto</c> or a
    /// single-query <c>LoadWith</c>) whose joins are outer, where the stitcher detects an absent
    /// link/child from a SQL null. Only the joined command is touched (a fresh list, never the builder's
    /// or a sibling's), the injection is idempotent and an explicit user setting that conflicts with a
    /// required value is rejected before execution.
    /// </summary>
    internal static void ApplyProviderOuterJoinNullSettings(QueryCommand cmd)
    {
        if (cmd.NavigationPaths is not { Count: > 0 } && !cmd.NeedsOuterJoinNullSettings)
            return;

        var required = (cmd.DataContext as DataContext)?.Dialect.OuterJoinNullSettings;
        if (required is not { Count: > 0 })
            return;

        List<KeyValuePair<string, string>>? merged = null;
        for (var i = 0; i < required.Count; i++)
        {
            var requirement = required[i];
            var current = FindSetting(cmd.Settings, requirement.Key);

            if (current is { } existing)
            {
                if (!string.Equals(existing.Value, requirement.Value, StringComparison.OrdinalIgnoreCase))
                    throw new QueryPreparationException(
                        $"The query sets the provider setting '{requirement.Key} = {existing.Value}', which conflicts with " +
                        $"'{requirement.Key} = {requirement.Value}' required by an outer-join query (an implicit reference " +
                        $"navigation or a JoinInto/single-query denormalized pair). Remove the " +
                        $"explicit setting or set it to '{requirement.Value}'.");

                continue;
            }

            merged ??= new List<KeyValuePair<string, string>>(cmd.Settings ?? []);
            merged.Add(requirement);
        }

        if (merged is not null)
            cmd.Settings = merged;
    }

    /// <summary>
    /// Renders a resolved navigation chain for diagnostics, e.g. <c>NavChild.Parent.Profile</c>. Shared
    /// with the in-memory reference lowering so both providers name a rejected scalar the same way.
    /// </summary>
    internal static string DisplayPath(IReadOnlyList<ResolvedNavigationHop> hops)
    {
        ArgumentNullException.ThrowIfNull(hops);

        var builder = new StringBuilder();
        for (var i = 0; i < hops.Count; i++)
        {
            if (i == 0)
                builder.Append(hops[i].DeclaringType.Name).Append('.');

            builder.Append(hops[i].Navigation.Name);
            if (i < hops.Count - 1)
                builder.Append('.');
        }

        return builder.ToString();
    }

    private static KeyValuePair<string, string>? FindSetting(IReadOnlyList<KeyValuePair<string, string>>? settings, string key)
    {
        if (settings is null)
            return null;

        for (var i = 0; i < settings.Count; i++)
        {
            if (string.Equals(settings[i].Key, key, StringComparison.OrdinalIgnoreCase))
                return settings[i];
        }

        return null;
    }

    /// <summary>
    /// Walks a projected expression and reports the first navigation scalar that is materialized without
    /// a nullable lift or coalesce. A nullable <c>Convert</c> and the left side of a <c>Coalesce</c> are
    /// treated as compensated, so the supported lifted and coalesced forms are not rejected.
    /// </summary>
    private sealed class NavigationNullabilityVisitor(IReadOnlyDictionary<ParameterExpression, string> paths) : ExpressionVisitor
    {
        private int _compensated;

        internal string? Path { get; private set; }

        internal string? Member { get; private set; }

        protected override Expression VisitUnary(UnaryExpression node)
        {
            if (node.NodeType == ExpressionType.Convert && Nullable.GetUnderlyingType(node.Type) is not null)
            {
                _compensated++;
                Visit(node.Operand);
                _compensated--;
                return node;
            }

            return base.VisitUnary(node);
        }

        protected override Expression VisitBinary(BinaryExpression node)
        {
            if (node.NodeType == ExpressionType.Coalesce)
            {
                _compensated++;
                Visit(node.Left);
                _compensated--;
                Visit(node.Right);
                return node;
            }

            // A null test over a navigation scalar is compensated by the test itself: the
            // generated presence predicate (BuildPresence) null-tests the joined key through
            // an object conversion, so the member under the test is not an uncompensated
            // scalar projection (the adapter Count/LongCount shapes consume exactly it).
            if (node.NodeType is ExpressionType.Equal or ExpressionType.NotEqual
                && (TypeFacts.IsNullLiteral(node.Left) || TypeFacts.IsNullLiteral(node.Right)))
            {
                var operand = TypeFacts.IsNullLiteral(node.Left) ? node.Right : node.Left;
                var literal = TypeFacts.IsNullLiteral(node.Left) ? node.Left : node.Right;
                _compensated++;
                Visit(operand);
                _compensated--;
                Visit(literal);
                return node;
            }

            return base.VisitBinary(node);
        }

        protected override Expression VisitMember(MemberExpression node)
        {
            if (Path is null
                && _compensated == 0
                && node.Expression is ParameterExpression parameter
                && paths.TryGetValue(parameter, out var path)
                && node.Type.IsValueType
                && Nullable.GetUnderlyingType(node.Type) is null)
            {
                Path = path;
                Member = node.Member.Name;
                return node;
            }

            return base.VisitMember(node);
        }
    }

    /// <summary>
    /// Fails closed when a projection materializes an unlifted non-nullable value scalar read through a
    /// reference navigation (#148-B A7): an absent principal yields SQL <c>NULL</c>, which the non-nullable
    /// result type cannot represent, so the silent column-default (or a raw reader error) is replaced with
    /// a diagnostic that names the navigation path and the result type. A nullable lift
    /// (<c>(int?)nav.Age</c>), a coalesce (<c>... ?? 0</c>) and a bool predicate projection are permitted.
    /// (Ported from main onto the HEAD fused preparation; called from PrepareColumns.)
    /// </summary>
    internal static void ValidateProjectionNullability(QueryCommand cmd, SelectExpression[]? selectList)
    {
        var paths = cmd.NavigationPaths;
        if (paths is not { Count: > 0 } || selectList is null)
            return;

        for (var i = 0; i < selectList.Length; i++)
        {
            var column = selectList[i];
            if (column.ProjectionItem is not null
                || column.Nullable
                || column.Expression is null
                || !column.PropertyType.IsValueType
                // A bool projection is a null-compensated predicate (SQL NULL -> false), so a navigation
                // scalar underneath it is not materialized as the scalar itself.
                || column.PropertyType == typeof(bool))
                continue;

            var visitor = new NavigationNullabilityVisitor(paths);
            visitor.Visit(column.Expression);
            if (visitor.Path is null)
                continue;

            throw new QueryPreparationException(
                $"The navigation scalar '{visitor.Path}.{visitor.Member}' is projected as the non-nullable type " +
                $"'{column.PropertyType}', but an absent principal yields SQL NULL, which cannot be stored in that type. " +
                $"Project it as a nullable value (for example '(int?)navigation.{visitor.Member}') or provide an explicit " +
                $"default (for example 'navigation.{visitor.Member} ?? 0').");
        }
    }

    /// <summary>Per-preparation expansion state: the join registry and the collision set.</summary>
    internal sealed class ExpansionState
    {
        private readonly QueryCommand _command;
        // D4: the join registry, its ordered entries and the parameter->path map are created on the
        // first write. A query whose lambdas navigate nothing (or whose navigations all fail to
        // resolve) never pays for three empty containers.
        private Dictionary<string, JoinEntry>? _byKey;
        private List<JoinEntry>? _joins;
        private Dictionary<ParameterExpression, string>? _paths;

        internal ExpansionState(QueryCommand command, Type srcType)
        {
            _command = command;
            ArgumentNullException.ThrowIfNull(srcType);
            ScopeIdentity = command;
            // A re-prepared command may already own aliases referenced by prepared columns.
            // Reuse those parameters without mutating the registry shared with a live clone.
            if (command.NavigationPaths is { Count: > 0 } paths)
                _paths = new(paths);
        }

        internal Binding? Bind(ParameterExpression? root) => root is null ? null : new(this, root);

        internal object ScopeIdentity { get; }

        internal bool HasNavigation => _joins is { Count: > 0 };

        internal JoinExpression[] JoinExpressions
        {
            get
            {
                if (_joins is not { Count: > 0 } joins)
                    return [];

                var result = new JoinExpression[joins.Count];
                for (var i = 0; i < joins.Count; i++)
                    result[i] = joins[i].Join;
                return result;
            }
        }

        /// <summary>Maps each joined parameter to the display form of the path it was created for.</summary>
        internal IReadOnlyDictionary<ParameterExpression, string>? NavigationPaths => _paths;

        internal int NewAliasOrdinal(ParameterExpression parameter)
        {
            if (_joins is not null)
                for (var i = 0; i < _joins.Count; i++)
                    if (ReferenceEquals(_joins[i].Parameter, parameter))
                        return i;
            return -1;
        }

        /// <summary>The joined parameter for the resolved path, creating the joins if needed.</summary>
        internal ParameterExpression GetOrCreate(ResolvedNavigationPath path)
            => GetOrCreate(path.Hops, path.Hops.Count);

        /// <summary>
        /// #148-B D-R3-5-SQL: expands only the declared reference prefix of a path whose final hop is a
        /// collection, returning the joined parameter of the last reference. A collection reached through
        /// a reference is then correlated off that joined alias, so an absent reference is a NULL key
        /// (LEFT JOIN) and the collection is empty rather than matching a default-valued foreign key.
        /// </summary>
        internal ParameterExpression GetOrCreateReferencePrefix(ResolvedNavigationPath path)
        {
            // #148-B r3: ClickHouse cannot correlate a subquery on a joined source alias, so a
            // collection reached through a reference is rejected with a precise diagnostic instead of
            // emitting SQL the engine fails on (NOT_IMPLEMENTED: can't find correlated column).
            if ((_command.DataContext as DataContext)?.Dialect is { SupportsReferenceToCollectionNavigation: false })
                throw new NotSupportedException(
                    "A collection reached through a reference navigation is not supported by this provider: " +
                    "it cannot correlate a subquery on a joined source. Query the collection from its own " +
                    "source or use an explicit join.");

            return GetOrCreate(path.Hops, path.Hops.Count - 1);
        }

        private ParameterExpression GetOrCreate(
            IReadOnlyList<ResolvedNavigationHop> hops,
            int hopCount)
        {
            JoinEntry? previous = null;
            var key = string.Empty;
            var display = hops[0].DeclaringType.Name;

            for (var i = 0; i < hopCount; i++)
            {
                var hop = hops[i];
                if (hop.IsCollection || hop.IsManyToMany || hop.Kind == RelationshipKind.ManyToMany)
                    throw new NotSupportedException(
                        $"The navigation '{hop.DeclaringType.Name}.{hop.Navigation.Name}' is a collection; " +
                        "implicit collection navigation is not supported yet (use an explicit join).");

                key = key.Length == 0 ? HopKey(hop) : key + ">" + HopKey(hop);
                display += "." + hop.Navigation.Name;

                if (_byKey is not null && _byKey.TryGetValue(key, out var existing))
                {
                    previous = existing;
                    continue;
                }

                if (_command.Joins is { } installed && _paths is not null)
                {
                    existing = null;
                    foreach (var join in installed)
                    {
                        if (join.SourceParameter is { } alias && alias.Type == hop.RelatedType
                            && _paths.TryGetValue(alias, out var path) && path == display)
                        {
                            existing = new JoinEntry(join, alias);
                            (_byKey ??= new(StringComparer.Ordinal))[key] = existing;
                            break;
                        }
                    }
                    if (existing is not null)
                    {
                        previous = existing;
                        continue;
                    }
                }

                // #148-B R2.2 occurrence identity: the left side of every non-first hop is the previous
                // hop's joined parameter (not a fresh same-typed parameter resolved by CLR type), so a
                // self-referential or same-typed chain binds each hop to its own occurrence. The first
                // hop keeps a declaring-type parameter, which resolves to the outer source.
                var leftParameter = previous is null
                    ? Expression.Parameter(hop.DeclaringType, "navigationLeft")
                    : previous.Parameter;
                var rightParameter = Expression.Parameter(hop.RelatedType, "navigation" + (_paths?.Count ?? 0));

                var (leftKeys, rightKeys) = hop.Direction == NavigationDirection.DependentToPrincipal
                    ? (hop.PrimaryLeg.ForeignKeys, hop.PrimaryLeg.PrincipalKeys)
                    : (hop.PrimaryLeg.PrincipalKeys, hop.PrimaryLeg.ForeignKeys);

                // One equality per ordered component, ANDed in declaration order. A single-column
                // relationship therefore produces exactly the one equality it produced before. The
                // shared helper handles a nullable foreign-key component against a non-nullable
                // principal: the lifted equality stays a plain SQL equality (a NULL component matches
                // nothing), it only makes the expression tree valid.
                Expression? joinCondition = null;
                for (var component = 0; component < leftKeys.Count; component++)
                {
                    var equality = JoinIntoSpecHelpers.BuildKeyEquality(
                        Expression.Property(leftParameter, leftKeys[component].PropertyInfo),
                        Expression.Property(rightParameter, rightKeys[component].PropertyInfo),
                        leftKeys[component].PropertyInfo.PropertyType,
                        "JoinInto");

                    joinCondition = joinCondition is null
                        ? equality
                        : Expression.AndAlso(joinCondition, equality);
                }

                // Retained inferring Lambda: the delegate Func<leftType, rightType, bool> is
                // built from two run-time types and cannot be named statically, and the
                // join-condition consumers read the declared Parameters directly
                // (SqlSourceRenderer.MakeJoin entity-type/alias scope, InjectJoinFilters
                // filter receivers) — an object-typed declared-parameter variant loses the
                // left-side alias qualification (counterproven pre-freeze, Step 6).
                var condition = Expression.Lambda(joinCondition!, leftParameter, rightParameter);

                var from = _command.DataContext?.GetFrom(hop.RelatedType, null)
                    ?? throw new NotSupportedException(
                        $"The navigation '{hop.DeclaringType.Name}.{hop.Navigation.Name}' cannot be expanded: " +
                        $"the source for '{hop.RelatedType.Name}' is not registered.");

                var entry = new JoinEntry(
                    new JoinExpression(condition, JoinType.Left)
                    {
                        EntityType = hop.RelatedType,
                        From = from,
                        SourceParameter = rightParameter,
                    },
                    rightParameter);

                (_byKey ??= new(StringComparer.Ordinal))[key] = entry;
                (_joins ??= []).Add(entry);
                (_paths ??= [])[rightParameter] = display;
                // Correlated collection terminals need their prefix alias immediately.
                _command.NavigationPaths = _paths;
                previous = entry;
            }

            return previous!.Parameter;
        }

        /// <summary>Builds the presence predicate for <c>nav == null</c> / <c>nav != null</c>.</summary>
        internal Expression BuildPresence(ResolvedNavigationPath path, bool isNull, IQueryRegistry? outerRegistry)
        {
            var parameter = GetOrCreate(path);
            var hop = path.FinalHop!;
            var keyProperties = JoinedKeys(hop);

            // One null test per ordered joined-key component, ANDed in declaration order: the LEFT JOIN
            // yields a row only when every component matched, so all joined key columns are NULL for an
            // absent row and non-NULL for a present one. A single-column relationship therefore produces
            // exactly the one test it produced before (never a null-safe "null == null" match).
            Expression? presence = null;
            for (var component = 0; component < keyProperties.Count; component++)
            {
                Expression key = Expression.Property(parameter, keyProperties[component].PropertyInfo);
                if (outerRegistry is not null)
                    key = OuterReference.Create(outerRegistry, key);

                // The presence predicate is SQL-only (this pass never runs for the in-memory
                // provider), so a non-nullable value key is null-tested through an object
                // conversion instead of a run-time Nullable<T> closing: the SQL translators
                // recognise the object null constant and render the member unchanged as an
                // IS [NOT] NULL test, for every key type, with no dynamic generic closing.
                Expression left;
                ConstantExpression nullConstant;
                if (key.Type.IsValueType && Nullable.GetUnderlyingType(key.Type) is null)
                {
                    left = Expression.Convert(key, typeof(object));
                    nullConstant = Expression.Constant(null, typeof(object));
                }
                else
                {
                    left = key;
                    nullConstant = Expression.Constant(null, key.Type);
                }

                var test = isNull ? Expression.Equal(left, nullConstant) : Expression.NotEqual(left, nullConstant);
                presence = presence is null ? test : Expression.AndAlso(presence, test);
            }

            return presence!;
        }

        private static IReadOnlyList<IPropertyMetadata> JoinedKeys(ResolvedNavigationHop hop)
            => hop.Direction == NavigationDirection.DependentToPrincipal
                ? hop.PrimaryLeg.PrincipalKeys
                : hop.PrimaryLeg.ForeignKeys;

        private static string HopKey(ResolvedNavigationHop hop)
            => $"{hop.DeclaringType.FullName}.{hop.Navigation.Name}";
    }

    /// <summary>One injected navigation join and the parameter that denotes its right-hand source.</summary>
    private sealed class JoinEntry(JoinExpression join, ParameterExpression parameter)
    {
        internal JoinExpression Join { get; } = join;
        internal ParameterExpression Parameter { get; } = parameter;
    }

    internal sealed class Binding(ExpansionState state, ParameterExpression root)
    {
        // D4: a supported collection terminal is not expanded here. It is lowered to a correlated
        // subquery by CorrelatedQueryExpressionVisitor once FROM/JOIN/columns are prepared, so this
        // pass only has to leave the whole call untouched instead of failing on the collection hop.
        private static readonly string[] CollectionTerminals = ["Any", "Count", "LongCount"];

        // #148-B D-R3-6-SQL: the supported reference-adapter terminals.
        private static readonly string[] AdapterTerminals = ["Any", "Count", "LongCount"];

        internal Expression? BindMember(MemberExpression node)
        {
            // The Count property of a declared collection is a supported terminal too; leave it for the
            // correlated visitor instead of expanding (and rejecting) the collection hop. A collection
            // reached through a reference prefix is rewritten onto the prefix's joined alias first
            // (#148-B D-R3-5-SQL), so an absent reference yields an empty collection.
            if (node.Member.Name == "Count"
                && node.Expression is { } countReceiver
                && TryResolve(countReceiver, out var countPath)
                && countPath.FinalHop is { IsCollection: true })
            {
                if (countPath.Hops.Count > 1)
                {
                    var joined = state.GetOrCreateReferencePrefix(countPath);
                    var collection = Expression.Property(joined, countPath.FinalHop.Navigation);
                    return Expression.MakeMemberAccess(collection, node.Member);
                }

                return node;
            }

            if (node.Member is PropertyInfo property && node.Expression is { } receiver
                && (ReferenceEquals(receiver, root) || receiver is MemberExpression)
                && FindRelationship(receiver.Type, property) is not null && TryResolve(node, out var path))
                return state.GetOrCreate(path);

            return null;
        }

        internal Expression? BindCall(MethodCallExpression node)
        {
            // #148-B D-R3-6-SQL: a reference-navigation AsEntityBuilder terminal is normalized to the
            // whole-reference access (the injected LEFT JOIN and its null semantics). The collection
            // adapter and the outside marker keep their existing handling.
            if (TryRewriteReferenceAdapterTerminal(node, out var adapterResult))
                return adapterResult;

            // D4 adapter: the whole call is lowered by the correlated visitor, which resolves the
            // navigation receiver itself.
            if (IsEntityBuilderAdapter(node))
                return node;

            if (TryGetCollectionTerminalReceiver(node, out var receiver) && TryResolve(receiver, out var path))
            {
                if (path.FinalHop is { IsCollection: true })
                {
                    // #148-B D-R3-5-SQL: a collection reached through a reference prefix is correlated
                    // off the prefix's joined alias; the absent reference is a NULL key (LEFT JOIN), so
                    // the collection is empty instead of matching a default-valued foreign key.
                    if (path.Hops.Count > 1)
                    {
                        var joined = state.GetOrCreateReferencePrefix(path);
                        return Expression.Call(node.Method, Expression.Property(joined, path.FinalHop.Navigation));
                    }

                    return node;
                }

                throw new NotSupportedException(
                    $"The navigation terminal '{node.Method.Name}' is only supported on a declared collection navigation; " +
                    $"'{receiver}' is a reference navigation.");
            }

            return null;
        }

        /// <summary>
        /// #148-B D-R3-6-SQL: normalizes <c>nav.AsEntityBuilder&lt;T&gt;().Any/Count/LongCount</c> on a
        /// declared reference navigation to the whole-reference presence (the same LEFT-JOIN null
        /// semantics as <c>nav != null</c>), returning 1/0 for the count forms. Returns
        /// <see langword="false"/> for the collection adapter and any shape the correlated visitor owns.
        /// </summary>
        private bool TryRewriteReferenceAdapterTerminal(MethodCallExpression node, out Expression result)
        {
            result = null!;

            if (Array.IndexOf(AdapterTerminals, node.Method.Name) < 0
                || node.Method.DeclaringType != typeof(EntityBuilderExtensions))
                return false;

            var builder = node.Object is { } instance
                ? instance
                : node.Arguments.Count > 0 ? TypeFacts.UnwrapConvert(node.Arguments[0]) : null;

            if (builder is not MethodCallExpression adapterCall
                || !IsEntityBuilderAdapter(adapterCall)
                || adapterCall.Arguments is not [Expression navigation]
                || !TryResolve(navigation, out var path)
                || path.FinalHop is not { IsCollection: false })
                return false;

            var presence = state.BuildPresence(path, isNull: false, outerRegistry: null);
            result = node.Method.Name switch
            {
                "Any" => presence,
                // The scalar 1/0 is shaped through the declared CLR type so the renderer emits an
                // explicit cast: a dialect whose integer CASE result is inferred narrowly (ClickHouse
                // returns UInt8 for `case when ... then 1 else 0 end`) would otherwise hand the
                // Int32/Int64 reader a value it rejects.
                "Count" => Expression.Convert(
                    Expression.Condition(presence, Expression.Constant(1L), Expression.Constant(0L)), typeof(int)),
                _ => Expression.Convert(
                    Expression.Condition(presence, Expression.Constant(1), Expression.Constant(0)), typeof(long)),
            };
            return true;
        }

        private static bool IsEntityBuilderAdapter(MethodCallExpression node)
            => node.Method.DeclaringType == typeof(EntityBuilderExtensions)
               && node.Method.Name == nameof(EntityBuilderExtensions.AsEntityBuilder);

        private static bool TryGetCollectionTerminalReceiver(MethodCallExpression node, out Expression receiver)
        {
            receiver = null!;
            if (node.Method.DeclaringType != typeof(Enumerable))
                return false;

            if (Array.IndexOf(CollectionTerminals, node.Method.Name) < 0 || node.Arguments is not [Expression source])
                return false;

            receiver = source;
            return true;
        }

        /// <summary>
        /// Resolve only a member operand. Its comparison and the null guard can both use
        /// the bound operand, without ever sending the original operand down two branches.
        /// </summary>
        internal Expression? BindScalar(Expression expression)
        {
            if (expression is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } convert)
                return BindScalar(convert.Operand) is { } value ? convert.Update(value) : null;
            if (expression is not MemberExpression { Expression: MemberExpression owner } member)
                return null;
            if (TryResolve(owner, out var path) && path.FinalHop is { IsCollection: false })
                return member.Update(state.GetOrCreate(path));
            return BindScalar(owner) is { } bound ? member.Update(bound) : null;
        }

        /// <summary>Builds <c>operand IS NULL OR expression</c> so an absent principal qualifies.</summary>
        internal static Expression CompensateAbsent(Expression expression, Expression operand)
        {
            // SQL-only, like BuildPresence: a non-nullable value operand is null-tested
            // through an object conversion instead of a run-time Nullable<T> closing; the
            // SQL translators render the member unchanged as IS NULL for every operand type.
            Expression nullable = operand;
            ConstantExpression nullConstant;
            if (operand.Type.IsValueType && Nullable.GetUnderlyingType(operand.Type) is null)
            {
                nullable = Expression.Convert(operand, typeof(object));
                nullConstant = Expression.Constant(null, typeof(object));
            }
            else
            {
                nullConstant = Expression.Constant(null, nullable.Type);
            }

            return Expression.OrElse(
                Expression.Equal(nullable, nullConstant),
                expression);
        }

        internal Expression? BindPresence(BinaryExpression node, IQueryRegistry? outerRegistry)
        {
            var operand = node.Left is ConstantExpression { Value: null } ? node.Right
                : node.Right is ConstantExpression { Value: null } ? node.Left : null;
            return operand is not null && TryResolve(operand, out var path)
                ? state.BuildPresence(path, node.NodeType == ExpressionType.Equal, outerRegistry)
                : null;
        }

        /// <summary>Resolves a pure declared-navigation member chain rooted at the lambda parameter.</summary>
        private bool TryResolve(Expression expression, out ResolvedNavigationPath path)
            => TryResolvePath(expression, root, state.ScopeIdentity, out path);
    }

    /// <summary>
    /// Resolves a declared-navigation member chain rooted at <paramref name="root"/> against the
    /// configured metadata, without expanding anything. Shared by the reference expansion and by the
    /// correlated-subquery lowering of collection terminals (D4). Returns <see langword="false"/> when
    /// the chain is not a pure navigation path, so a non-navigation member can fall through unchanged.
    /// </summary>
    internal static bool TryResolvePath(Expression expression, ParameterExpression root, object scopeIdentity, out ResolvedNavigationPath path)
    {
        path = null!;
        expression = TypeFacts.UnwrapConvert(expression);
        if (expression is not MemberExpression member)
            return false;

        // Descend to the lexical root once. Resolve each hop on the way back, without
        // rebuilding a MemberExpression chain and sending it through another resolver.
        List<ResolvedNavigationHop>? hops = null;
        if (!TryCollectHops(member, root, ref hops))
            return false;

        path = new ResolvedNavigationPath(scopeIdentity, new NavigationSourceBinding(scopeIdentity, root, root, root.Type), hops!);
        return true;
    }

    private static bool TryCollectHops(MemberExpression member, ParameterExpression root,
        ref List<ResolvedNavigationHop>? hops)
    {
        if (member.Member is not PropertyInfo property)
            return false;
        var type = root.Type;
        if (!ReferenceEquals(member.Expression, root))
        {
            if (member.Expression is not MemberExpression owner || !TryCollectHops(owner, root, ref hops))
                return false;
            if (hops![^1].IsCollection)
                return false;
            type = hops[^1].RelatedType;
        }
        if (FindRelationship(type, property) is not { } relationship)
            return false;
        (hops ??= []).Add(NavigationPathResolver.ResolveHop(relationship));
        return true;
    }

    private static IRelationshipMetadata? FindRelationship(Type entityType, PropertyInfo member)
    {
        var relationships = DataContextExtensions.ResolveMetadata(null, entityType).Relationships;
        for (var i = 0; i < relationships.Count; i++)
        {
            if (relationships[i].Navigation is { } navigation && navigation.Equals(member))
                return relationships[i];
        }

        return null;
    }
}
