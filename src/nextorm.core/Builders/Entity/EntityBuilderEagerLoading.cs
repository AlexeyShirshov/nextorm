using System.Collections;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;

namespace NextORM.Core;

/// <summary>
/// Non-generic view over one eager-load declaration, so the shared graph walker can traverse a nested
/// declaration without knowing the parent/child types at compile time. Implemented by
/// <see cref="IEagerLoadSpec{TEntity}"/>; carries no public surface.
/// </summary>
internal interface IEagerLoadNodeSpec
{
    /// <summary>
    /// Canonical structural fingerprint of this declaration (parent/child types, collection member and
    /// key identity). It is the per-level segment of the node's ancestor-composite identity, so two
    /// declarations with the same fingerprint are the same graph node.
    /// </summary>
    string ShapeKey { get; }

    /// <summary>
    /// The plan-cache identity this declaration contributes to the command's
    /// <see cref="QueryCommand.EagerLoadShape"/>. It defaults to <see cref="ShapeKey"/>, so the legacy
    /// explicit-key shape is unchanged; a declaration whose explicit keys select a declared relationship
    /// returns the canonical metadata relationship identity instead, so the explicit-key and the
    /// inferred-metadata form of the same 1:N declaration key the very same plan entry.
    /// </summary>
    string PlanShapeKey => ShapeKey;

    /// <summary>
    /// The parent-side collection member this declaration targets, or <c>null</c> when the collection
    /// expression is not a direct field/property.
    /// </summary>
    MemberInfo? CollectionMember { get; }

    /// <summary>
    /// The eager-load strategy requested for this declaration (the <c>LoadWith</c> argument, so
    /// <see cref="EagerLoadMode.Default"/> means "inherit the graph-wide mode").
    /// </summary>
    EagerLoadMode RequestedMode { get; }

    /// <summary>
    /// Resolves the child query builder for <paramref name="context"/> (the child-query factory is invoked
    /// at most once per <c>(declaration, context)</c>), so the graph walker can inspect the child's own
    /// nested declarations. It builds no command, writes no cache and never touches
    /// <see cref="QueryCommand.Cache"/>.
    /// </summary>
    /// <param name="context">The data context the child query is built from.</param>
    /// <returns>The resolved child builder, viewed as an eager-load node source.</returns>
    IEagerLoadNodeSource ResolveChildNodeSource(IDataContext context);

    void DescribeSplitAccess(DataContext context, QueryFilterScope parentScope,
        List<EntityAccessRequirements?> requirements, CancellationToken cancellationToken);

    /// <summary>
    /// The number of flattened projection items this declaration <b>alone</b> occupies in a single-query
    /// result row, its descendants excluded: one child item for a one-to-many or reference declaration, the
    /// link item followed by the child item (<see cref="IJoinIntoManyToManySpec.ItemCount"/>) for a
    /// many-to-many declaration. The single-query row layout and the stitcher's per-node stride both derive
    /// from this number, so a wide slice can never be strided as a narrow one.
    /// </summary>
    int OwnItemCount => 1;

    /// <summary>
    /// The number of flattened projection items this declaration's subtree contributes to a single
    /// denormalized result set: this node plus every descendant. It lays out the nested columns of the
    /// single-query join chain and fails closed before a graph exceeds the projection arity. Resolving the
    /// child factories is memoized per <c>(declaration, context)</c>, so no factory is invoked twice.
    /// </summary>
    /// <param name="context">The data context used to resolve child query builders.</param>
    /// <returns>The subtree item count (at least one).</returns>
    int SubtreeItemCount(IDataContext context);
}

/// <summary>
/// Non-generic view over an entity builder's ordered eager-load declarations, so the graph walker can
/// recurse across the declared child types without reflection or reference identity. Implemented by
/// <see cref="EntityBuilder{TEntity}"/>; carries no public surface.
/// </summary>
internal interface IEagerLoadNodeSource
{
    /// <summary>
    /// The declarations carried by this builder, in declaration order, or <c>null</c> when it carries
    /// none.
    /// </summary>
    IReadOnlyList<IEagerLoadNodeSpec>? EagerLoadNodeSpecs { get; }
}

/// <summary>
/// A single split-query eager-load specification stored on an <see cref="EntityBuilder{TEntity}"/>:
/// the parent-side collection member, the factory that builds the child query, and the two key
/// selectors used to join the two result sets in memory.
/// </summary>
/// <typeparam name="TEntity">The parent entity type the builder projects.</typeparam>
internal interface IEagerLoadSpec<TEntity> : IEagerLoadNodeSpec
{
    /// <summary>
    /// Loads and assigns the child collection after the parent query
    /// The loader issues one child query per key chunk, rather than one query per parent.
    /// </summary>
    /// <param name="context">The data context the child query is built from.</param>
    /// <param name="parentScope">The parent command's global-query-filter scope, inherited by the child side.</param>
    /// <param name="parents">The already materialized parents, in the order the parent query returned them.</param>
    /// <param name="accessGrant">The split invocation's preflight authorization.</param>
    void Execute(IDataContext context, QueryFilterScope parentScope, IReadOnlyList<TEntity> parents,
        EntityAccessRequirements.Grant? accessGrant = null);

    /// <summary>
    /// Asynchronously loads and assigns the child collection after the parent query.
    /// The loader issues one child query per key chunk, rather than one query per parent.
    /// </summary>
    /// <param name="context">The data context the child query is built from.</param>
    /// <param name="parentScope">The parent command's global-query-filter scope, inherited by the child side.</param>
    /// <param name="parents">The already materialized parents, in the order the parent query returned them.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <returns>A task that completes when the children have been loaded and assigned.</returns>
    /// <param name="accessGrant">The split invocation's preflight authorization.</param>
    Task ExecuteAsync(IDataContext context, QueryFilterScope parentScope, IReadOnlyList<TEntity> parents,
        CancellationToken cancellationToken, EntityAccessRequirements.Grant? accessGrant = null);

    /// <summary>
    /// Builds the single-query (<c>EagerLoadMode.SingleQuery</c>) equivalent of this split-query specification: an
    /// explicit-key <c>JoinInto</c> declaration whose <c>ON</c> predicate equates the two key selectors
    /// and folds in the child query's own <c>Where</c> condition, re-rooted onto the child join
    /// parameter, so a <c>LEFT JOIN</c> keeps childless parents while filtering the children.
    /// </summary>
    /// <param name="context">The data context used to build the child query.</param>
    /// <param name="parentScope">The parent command's global-query-filter scope, folded into a per-parent paging child.</param>
    /// <param name="childSource">Receives the resolved <c>FROM</c> source of the joined child.</param>
    /// <returns>The join specification consumed by the pair command and the stitcher.</returns>
    IJoinIntoSpec<TEntity> ToJoinIntoSpec(IDataContext context, QueryFilterScope parentScope, out FromExpression childSource);

    /// <summary>
    /// Whether this load's child query requests a per-parent top-N (a child <c>Limit</c>/<c>Offset</c>/
    /// <c>Page</c>). Such a requirement is lowered by the split loader and the single-query join to a
    /// <c>row_number() over (partition by &lt;child key&gt;)</c> source whose page bounds filter each
    /// partition, so the child page is applied independently to every parent. Building the child here is
    /// what makes the paging visible to preparation; the built child is reused by execution, so the
    /// child-query factory is invoked at most once per load.
    /// </summary>
    /// <param name="context">The data context used to build the child query.</param>
    /// <returns><see langword="true"/> when the child query pages per parent.</returns>
    bool RequiresPerParentTopN(IDataContext context);

    /// <summary>
    /// Validates a per-parent paging child (if any) against the shapes the ranked child source can
    /// lower, throwing before any SQL is built or executed. The split loader and the single-query join
    /// call this through this shared seam so a child the ranked lowering cannot render fails closed
    /// instead of being silently dropped. A non-paged child is a no-op.
    /// </summary>
    /// <param name="context">The data context used to build the child query.</param>
    /// <exception cref="NotSupportedException">
    /// The child pages per parent and carries a shape the ranked source cannot fold in, or pages per
    /// parent without a window ordering.
    /// </exception>
    void ValidatePerParentPaging(IDataContext context);

    /// <summary>
    /// Builds the single-query plan of this declaration: its own <c>JoinInto</c> clause (folded with the
    /// child's own <c>Where</c>) followed, recursively, by one join per declared descendant, together with
    /// the flattened projection item types of the whole subtree. A child that carries a nested graph is
    /// planned as a nested graph; an unexpressible child shape or a nested per-parent page fails closed
    /// here, before any SQL is built or executed and without silently dropping the nested metadata.
    /// </summary>
    /// <param name="context">The data context used to build the child query.</param>
    /// <param name="parentScope">The parent command's global-query-filter scope.</param>
    /// <param name="baseItemNumber">
    /// The 1-based accumulated-projection item this subtree's own first join occupies (<c>Item1</c> is
    /// the query root), so a nested join can resolve the item that holds its direct parent even when a
    /// CLR type repeats at several depths.
    /// </param>
    /// <param name="parentItemNumber">The 1-based accumulated-projection item holding this subtree root's direct parent.</param>
    /// <returns>The single-query plan of this declaration's subtree.</returns>
    /// <exception cref="NotSupportedException">
    /// The child carries a shape the single-query fold cannot render, or a nested graph requests a
    /// per-parent top-N the ranked source cannot lower.
    /// </exception>
    EagerLoadSingleQueryPlan<TEntity> PlanSingleQuery(IDataContext context, QueryFilterScope parentScope, int baseItemNumber, int parentItemNumber);
}

/// <summary>
/// Non-generic-per-level view of a single-query eager-load node that can assemble itself and its
/// descendants from one flattened denormalized result set, reusing the section-7 assignment contract at
/// every level. Implemented by <see cref="EagerLoadSpec{TEntity,TChild,TKey}"/>; carries no public surface.
/// </summary>
/// <typeparam name="TEntity">The parent entity type of the node.</typeparam>
internal interface IEagerSingleQueryStitch<TEntity>
{
    /// <summary>
    /// Assigns this node's children from the flattened <paramref name="rows"/> and, recursively, does the
    /// same for every descendant with the children it just assigned as the next level's parents. A node
    /// without descendants is level-one behavior. A null key never matches and never crashes.
    /// </summary>
    /// <param name="parents">The canonical parents of this level, in first-occurrence order.</param>
    /// <param name="rows">The flattened denormalized rows, in result order.</param>
    /// <param name="columns">The <c>Item1..ItemN</c> accessors of the row projection.</param>
    /// <param name="parentColumn">The zero-based column holding this node's parent item.</param>
    /// <param name="childColumn">The zero-based column holding this node's own item.</param>
    /// <param name="context">The data context used to resolve descendant builders.</param>
    void StitchSingleQuery(
        IReadOnlyList<TEntity> parents,
        IReadOnlyList<object?> rows,
        IReadOnlyList<PropertyInfo> columns,
        int parentColumn,
        int childColumn,
        IDataContext context);
}

/// <summary>
/// The single-query plan of one top-level eager-load declaration: the stitching specification the stitcher
/// consumes (whose <see cref="IJoinIntoSpec{TEntity}.ItemTypes"/> is the flattened subtree), every join
/// clause of the subtree (the declaration's own join followed by its descendants', pre-order), and the
/// flattened projection item types.
/// </summary>
/// <typeparam name="TEntity">The root entity type.</typeparam>
internal sealed class EagerLoadSingleQueryPlan<TEntity>
{
    /// <summary>Initializes the plan.</summary>
    /// <param name="spec">The top-level stitching specification.</param>
    /// <param name="joins">The join clauses, pre-order.</param>
    /// <param name="itemTypes">The flattened projection item types.</param>
    public EagerLoadSingleQueryPlan(IJoinIntoSpec<TEntity> spec, IReadOnlyList<JoinExpression> joins, IReadOnlyList<Type> itemTypes)
    {
        Spec = spec;
        Joins = joins;
        ItemTypes = itemTypes;
    }

    /// <summary>The top-level stitching specification.</summary>
    public IJoinIntoSpec<TEntity> Spec { get; }

    /// <summary>The join clauses of this declaration and its descendants, pre-order.</summary>
    public IReadOnlyList<JoinExpression> Joins { get; }

    /// <summary>The flattened projection item types of this declaration's subtree.</summary>
    public IReadOnlyList<Type> ItemTypes { get; }
}

/// <summary>
/// Builds the portable per-component membership predicate the split loader uses to fetch the candidate
/// children of one key chunk: <c>x.C1 in (..) AND x.C2 in (..) AND ...</c>. Each component takes part in
/// the declaration order and is rendered as its own typed <c>List&lt;T&gt;.Contains</c>, never a boxed
/// list, so the provider sees a plain <c>IN</c> per component and the parameter count is the sum over the
/// components. The predicate may over-select when the components are correlated: the in-memory
/// stitching matches the full ordered key tuple and drops every row whose pair was not requested.
/// </summary>
internal static class EagerLoadInPredicate
{
    /// <summary>Builds the typed predicate over <typeparamref name="T"/> for the supplied components.</summary>
    /// <typeparam name="T">The entity type the components are read from.</typeparam>
    /// <param name="properties">The component members, in declaration order.</param>
    /// <param name="componentValues">One value list per component, aligned with <paramref name="properties"/>.</param>
    /// <returns>The membership predicate.</returns>
    internal static Expression<Func<T, bool>> Build<T>(
        IReadOnlyList<PropertyInfo> properties,
        IReadOnlyList<IReadOnlyList<object?>> componentValues)
        => (Expression<Func<T, bool>>)Build(typeof(T), properties, componentValues);

    /// <summary>Builds the typed predicate over the runtime <paramref name="entityType"/>.</summary>
    /// <param name="entityType">The entity type the components are read from.</param>
    /// <param name="properties">The component members, in declaration order.</param>
    /// <param name="componentValues">One value list per component, aligned with <paramref name="properties"/>.</param>
    /// <returns>The membership predicate.</returns>
    internal static LambdaExpression Build(
        Type entityType,
        IReadOnlyList<PropertyInfo> properties,
        IReadOnlyList<IReadOnlyList<object?>> componentValues)
    {
        ArgumentNullException.ThrowIfNull(entityType);
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(componentValues);
        if (properties.Count == 0)
            throw new ArgumentException("A membership predicate needs at least one component.", nameof(properties));
        if (properties.Count != componentValues.Count)
            throw new ArgumentException("Every component needs one value list.", nameof(componentValues));

        var parameter = Expression.Parameter(entityType, "x");
        Expression? body = null;
        for (var i = 0; i < properties.Count; i++)
        {
            var property = properties[i];
            var list = CreateValueList(property.PropertyType, componentValues[i]);
            var listType = list.GetType();
            var contains = listType.GetMethod(nameof(List<object>.Contains), [property.PropertyType])
                ?? throw new InvalidOperationException(
                    $"The typed value list for '{property.Name}' exposes no Contains member.");
            var call = Expression.Call(
                Expression.Constant(list, listType),
                contains,
                Expression.Property(parameter, property));
            body = body is null ? call : Expression.AndAlso(body, call);
        }

        return Expression.Lambda(
            typeof(Func<,>).MakeGenericType(entityType, typeof(bool)),
            body!,
            parameter);
    }

    /// <summary>
    /// Creates the strongly typed list for one component. A parent and a child component may differ in
    /// nullability only; the value is unboxed to the underlying type and the list itself carries the
    /// member's exact CLR type, so the SQL translator binds the same parameter shape as a typed
    /// <c>Contains</c>.
    /// </summary>
    private static IList CreateValueList(Type propertyType, IReadOnlyList<object?> values)
    {
        var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(propertyType))!;
        for (var i = 0; i < values.Count; i++)
            list.Add(ConvertValue(values[i], propertyType));

        return list;
    }

    private static object? ConvertValue(object? value, Type propertyType)
    {
        if (value is null || propertyType.IsInstanceOfType(value))
            return value;

        var target = Nullable.GetUnderlyingType(propertyType) ?? propertyType;
        if (target.IsInstanceOfType(value))
            return value;

        if (target.IsEnum)
            return Enum.ToObject(target, value);

        return Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// The split-execution key plan of one metadata-driven eager-load declaration: the ordered parent/child
/// component getters, the chunking policy and the child acquisition commands. Component <c>i</c> pairs with
/// component <c>i</c> within each side; nothing here matches by member name, and no component is ever
/// dropped. The two legs may have different arities (a many-to-many parent key mapped onto a single-child
/// key through the junction), so each side is carried and chunked on its own.
/// </summary>
/// <typeparam name="TEntity">The parent entity type.</typeparam>
/// <typeparam name="TChild">The related entity type.</typeparam>
internal sealed class MetadataEagerLoadKeyPlan<TEntity, TChild>
{
    /// <summary>The key-chunk cap shared with the explicit-key loader.</summary>
    internal const int KeyChunkSize = 1000;

    /// <summary>
    /// The parameter budget one child command may spend. SQL Server caps a command at 2100 parameters;
    /// 2000 leaves headroom for the child query's own parameters. The effective chunk size is
    /// <c>min(KeyChunkSize, ParameterLimit / max(parentComponents, childComponents))</c>, so a chunk never
    /// binds more than <see cref="ParameterLimit"/> key parameters in total (1000 for one component, 1000
    /// for two, 666 for three).
    /// </summary>
    internal const int ParameterLimit = 2000;

    private readonly Func<TEntity, object?>[] _parentGetters;
    private readonly Func<TChild, object?>[] _childGetters;
    private readonly Func<TEntity, object> _parentKey;
    private readonly Func<TChild, object> _childKey;

    /// <summary>Initializes the plan from the validated ordered key legs.</summary>
    /// <param name="parentProperties">The ordered parent-side key components.</param>
    /// <param name="childProperties">The ordered child-side key components.</param>
    public MetadataEagerLoadKeyPlan(
        IReadOnlyList<PropertyInfo> parentProperties,
        IReadOnlyList<PropertyInfo> childProperties)
    {
        ArgumentNullException.ThrowIfNull(parentProperties);
        ArgumentNullException.ThrowIfNull(childProperties);
        if (parentProperties.Count == 0 || childProperties.Count == 0)
            throw new ArgumentException(
                "A key plan needs at least one component on each side.", nameof(parentProperties));

        var widest = Math.Max(parentProperties.Count, childProperties.Count);
        ChunkSize = Math.Max(1, Math.Min(KeyChunkSize, ParameterLimit / widest));

        _parentGetters = new Func<TEntity, object?>[parentProperties.Count];
        _childGetters = new Func<TChild, object?>[childProperties.Count];
        for (var i = 0; i < parentProperties.Count; i++)
            _parentGetters[i] = CompileGetter<TEntity>(parentProperties[i]);
        for (var i = 0; i < childProperties.Count; i++)
            _childGetters[i] = CompileGetter<TChild>(childProperties[i]);

        ParentProperties = parentProperties;
        ChildProperties = childProperties;
        ParentKeyExpression = JoinIntoSpecHelpers.BuildKeySelector<TEntity>(parentProperties);
        ChildKeyExpression = JoinIntoSpecHelpers.BuildKeySelector<TChild>(childProperties);
        _parentKey = ParentKeyExpression.Compile();
        _childKey = ChildKeyExpression.Compile();
    }

    /// <summary>The boxed structural parent-key selector (a single value or a <see cref="JoinIntoKey"/>).</summary>
    public Expression<Func<TEntity, object>> ParentKeyExpression { get; }

    /// <summary>The boxed structural child-key selector (a single value or a <see cref="JoinIntoKey"/>).</summary>
    public Expression<Func<TChild, object>> ChildKeyExpression { get; }

    /// <summary>The parent-side components, in declaration order.</summary>
    public IReadOnlyList<PropertyInfo> ParentProperties { get; }

    /// <summary>The child-side components, in declaration order.</summary>
    public IReadOnlyList<PropertyInfo> ChildProperties { get; }

    /// <summary>The maximum number of distinct parent keys one child command may request.</summary>
    public int ChunkSize { get; }

    /// <summary>The boxed structural parent key (a single value or a <see cref="JoinIntoKey"/>).</summary>
    public Func<TEntity, object> ParentKey => _parentKey;

    /// <summary>The boxed structural child key (a single value or a <see cref="JoinIntoKey"/>).</summary>
    public Func<TChild, object> ChildKey => _childKey;

    /// <summary>
    /// Whether every parent component value is non-null. A parent with any null key component matches
    /// nothing: a null is not a value, so no child can carry it.
    /// </summary>
    /// <param name="parent">The parent row.</param>
    /// <returns><see langword="true"/> when the parent key is complete.</returns>
    public bool IsMatchable(TEntity parent)
    {
        for (var i = 0; i < _parentGetters.Length; i++)
        {
            if (_parentGetters[i](parent) is null)
                return false;
        }

        return true;
    }

    /// <summary>Whether every child key component value is non-null, so the child is matchable.</summary>
    /// <param name="child">The child row.</param>
    /// <returns><see langword="true"/> when the child key is complete.</returns>
    public bool IsMatchableChild(TChild child)
    {
        for (var i = 0; i < _childGetters.Length; i++)
        {
            if (_childGetters[i](child) is null)
                return false;
        }

        return true;
    }

    /// <summary>The per-component parent values of <paramref name="chunk"/>, aligned with the components.</summary>
    /// <param name="chunk">One chunk of distinct matchable parents.</param>
    /// <returns>One value list per component.</returns>
    public IReadOnlyList<IReadOnlyList<object?>> ParentValues(IReadOnlyList<TEntity> chunk)
    {
        var values = new List<object?>[_parentGetters.Length];
        for (var i = 0; i < values.Length; i++)
            values[i] = new List<object?>(chunk.Count);

        for (var i = 0; i < chunk.Count; i++)
        {
            var parent = chunk[i];
            for (var component = 0; component < values.Length; component++)
                values[component].Add(_parentGetters[component](parent));
        }

        return values;
    }

    /// <summary>
    /// Enumerates the distinct, key-complete parents in chunks of <see cref="ChunkSize"/>, preserving the
    /// parent order. Duplicate parent keys are requested once; an incomplete key is never requested.
    /// </summary>
    /// <param name="parents">The materialized parents.</param>
    /// <returns>The key chunks.</returns>
    public IEnumerable<List<TEntity>> Chunks(IReadOnlyList<TEntity> parents)
    {
        var seen = new HashSet<object>();
        var chunk = new List<TEntity>();
        for (var i = 0; i < parents.Count; i++)
        {
            var parent = parents[i];
            if (!IsMatchable(parent) || !seen.Add(_parentKey(parent)))
                continue;

            chunk.Add(parent);
            if (chunk.Count == ChunkSize)
            {
                yield return chunk;
                chunk = [];
            }
        }

        if (chunk.Count > 0)
            yield return chunk;
    }

    /// <summary>Builds the child predicate for one chunk: every component <c>IN</c> its parent values.</summary>
    /// <param name="chunk">One chunk of distinct matchable parents.</param>
    /// <returns>The child predicate.</returns>
    public Expression<Func<TChild, bool>> BuildPredicate(IReadOnlyList<TEntity> chunk)
        => EagerLoadInPredicate.Build<TChild>(ChildProperties, ParentValues(chunk));

    /// <summary>
    /// Builds the child command for one chunk. Per-parent top-N stays on the existing ranked lowering: the
    /// child command is marked for per-parent paging and its typed key member becomes the window
    /// partition. A composite key cannot be a single partition expression, so that combination fails
    /// closed rather than silently applying the page globally.
    /// </summary>
    /// <param name="child">The scoped child builder.</param>
    /// <param name="chunk">One chunk of distinct matchable parents.</param>
    /// <returns>The child command.</returns>
    public QueryCommand<TChild> BuildChildCommand(EntityBuilder<TChild> child, IReadOnlyList<TEntity> chunk)
    {
        var command = child.Where(BuildPredicate(chunk)).ToCommand();

        if (EntityBuilderEagerLoading.HasPerParentTopN(child))
        {
            if (!child.DataProvider.NeedMapping)
                throw EntityBuilderEagerLoading.PerParentTopNNotSupported();

            EntityBuilderEagerLoading.ValidatePerParentPagingChild(child);

            if (_parentGetters.Length > 1)
                throw new NotSupportedException(
                    "LoadWith cannot apply Limit/Offset/Page to a child query of a composite-key relationship: " +
                    "the per-parent partition needs a single key component. Remove the child paging or use an " +
                    "explicit join.");

            command.PerParentPaging = true;
            command.PerParentPartition = BuildPartitionLambda();
        }

        return command;
    }

    /// <summary>
    /// Runs one child command per key chunk and returns the children grouped by their boxed full key,
    /// keeping the order the child query returned them in. A child with any null key component is not
    /// matchable and is skipped.
    /// </summary>
    /// <param name="child">The scoped child builder.</param>
    /// <param name="parents">The materialized parents.</param>
    /// <param name="loaded">Receives every loaded child, so the caller can recurse into nested declarations.</param>
    /// <returns>The children grouped by their full key.</returns>
    /// <param name="accessGrant">The split invocation's preflight authorization.</param>
    public Dictionary<object, List<TChild>> Load(EntityBuilder<TChild> child, IReadOnlyList<TEntity> parents,
        List<TChild>? loaded, EntityAccessRequirements.Grant? accessGrant = null)
    {
        var grouped = new Dictionary<object, List<TChild>>();
        foreach (var chunk in Chunks(parents))
        {
            var children = EntityBuilderEagerLoading.ReadSplit(BuildChildCommand(child, chunk), accessGrant);
            loaded?.AddRange(children);
            AddChildren(grouped, children);
        }

        return grouped;
    }

    /// <summary>Asynchronous counterpart of <see cref="Load"/>.</summary>
    /// <param name="child">The scoped child builder.</param>
    /// <param name="parents">The materialized parents.</param>
    /// <param name="loaded">Receives every loaded child.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <returns>The children grouped by their full key.</returns>
    /// <param name="accessGrant">The split invocation's preflight authorization.</param>
    public async Task<Dictionary<object, List<TChild>>> LoadAsync(
        EntityBuilder<TChild> child,
        IReadOnlyList<TEntity> parents,
        List<TChild>? loaded,
        CancellationToken cancellationToken, EntityAccessRequirements.Grant? accessGrant = null)
    {
        var grouped = new Dictionary<object, List<TChild>>();
        foreach (var chunk in Chunks(parents))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var children = await EntityBuilderEagerLoading.ReadSplitAsync(BuildChildCommand(child, chunk), accessGrant, cancellationToken).ConfigureAwait(false);
            loaded?.AddRange(children);
            AddChildren(grouped, children);
        }

        return grouped;
    }

    /// <summary>Adds the matchable children to their full-key group, preserving child-query order.</summary>
    /// <param name="grouped">The grouping being built.</param>
    /// <param name="children">The children of one chunk.</param>
    public void AddChildren(Dictionary<object, List<TChild>> grouped, List<TChild> children)
    {
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            if (!IsMatchableChild(child))
                continue;

            var key = _childKey(child);
            if (!grouped.TryGetValue(key, out var items))
                grouped[key] = items = [];

            items.Add(child);
        }
    }

    /// <summary>
    /// Builds the typed partition selector of a single-component key, used by the metadata-driven
    /// single-query per-parent paging source. A composite key is rejected by the caller before this runs.
    /// </summary>
    internal LambdaExpression BuildPartitionLambda()
    {
        var property = ChildProperties[0];
        var parameter = Expression.Parameter(typeof(TChild), "x");
        return Expression.Lambda(
            typeof(Func<,>).MakeGenericType(typeof(TChild), property.PropertyType),
            Expression.Property(parameter, property),
            parameter);
    }

    private static Func<T, object?> CompileGetter<T>(PropertyInfo property)
    {
        var parameter = Expression.Parameter(typeof(T), "x");
        var lambda = Expression.Lambda<Func<T, object?>>(
            Expression.Convert(Expression.Property(parameter, property), typeof(object)),
            parameter);
        if (InMemoryIrInterpreter.TryCreateFunc<T, object?>(lambda, out var interpreted))
            return interpreted;
        InMemoryIrFallbackCounters.Increment("eager-getter");
        return lambda.Compile();
    }
}

/// <summary>
/// Order-preserving occurrence grouping for a split many-to-many load. Each valid link is one element:
/// a repeated link repeats its child, a dangling link contributes nothing, and two collections over the
/// same link table never share state because every declaration builds its own grouping. Children keep the
/// order the child query returned; a parent key never appears with a child it was not linked to.
/// </summary>
internal static class MetadataManyToManyAssignment
{
    /// <summary>Groups the linked children by parent key, preserving the declared occurrence count.</summary>
    /// <typeparam name="TChild">The related entity type.</typeparam>
    /// <param name="links">The valid <c>(parentKey, childKey)</c> links, one entry per physical link row.</param>
    /// <param name="children">The children materialized by the child query, in child-query order.</param>
    /// <param name="childKey">The boxed full child key, or <see langword="null"/> when the child is unmatchable.</param>
    /// <returns>The children of every linked parent.</returns>
    public static Dictionary<object, List<TChild>> Group<TChild>(
        IReadOnlyList<(object ParentKey, object ChildKey)> links,
        IReadOnlyList<TChild> children,
        Func<TChild, object?> childKey)
    {
        ArgumentNullException.ThrowIfNull(links);
        ArgumentNullException.ThrowIfNull(children);
        ArgumentNullException.ThrowIfNull(childKey);

        // A child key maps to every parent that links it, repeated once per physical link row.
        var parentsByChild = new Dictionary<object, List<object>>();
        for (var i = 0; i < links.Count; i++)
        {
            var (parentKey, linkChildKey) = links[i];
            if (!parentsByChild.TryGetValue(linkChildKey, out var parentKeys))
                parentsByChild[linkChildKey] = parentKeys = [];

            parentKeys.Add(parentKey);
        }

        var grouped = new Dictionary<object, List<TChild>>();
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            var key = childKey(child);
            if (key is null || !parentsByChild.TryGetValue(key, out var parentKeys))
                continue;

            for (var link = 0; link < parentKeys.Count; link++)
            {
                var parentKey = parentKeys[link];
                if (!grouped.TryGetValue(parentKey, out var items))
                    grouped[parentKey] = items = [];

                items.Add(child);
            }
        }

        return grouped;
    }

    /// <summary>
    /// Applies a per-parent page to every grouped surviving-occurrence list, in list order. The caller
    /// passes the list only after a dangling link and a cartesian repeat of one junction row have been
    /// discarded, so neither consumes a slot and the page counts surviving junction occurrences.
    /// </summary>
    /// <typeparam name="TChild">The related entity type.</typeparam>
    /// <param name="grouped">The per-parent occurrence lists, in occurrence order.</param>
    /// <param name="paging">The page to apply; <see cref="Paging.IsEmpty"/> leaves every list untouched.</param>
    public static void ApplyPage<TChild>(Dictionary<object, List<TChild>> grouped, Paging paging)
    {
        ArgumentNullException.ThrowIfNull(grouped);
        if (paging.IsEmpty)
            return;

        var offset = paging.Offset;
        var limit = paging.Limit;
        var keys = new List<object>(grouped.Keys);
        for (var i = 0; i < keys.Count; i++)
        {
            var items = grouped[keys[i]];
            if (offset > 0)
            {
                if (offset >= items.Count)
                {
                    items.Clear();
                    continue;
                }

                items.RemoveRange(0, offset);
            }

            if (limit > 0 && items.Count > limit)
                items.RemoveRange(limit, items.Count - limit);
        }
    }
}

/// <summary>
/// Buffered reference resolution and assignment for the split loader. A reference navigation resolves to
/// exactly zero or one <b>full identity</b>: repeated physical rows of the same identity collapse, while
/// two distinct identities are rejected before any parent is mutated. The error therefore never escapes
/// after a partial assignment.
/// </summary>
internal static class MetadataReferenceAssignment
{
    /// <summary>
    /// Resolves the single related row of one parent. A candidate list with no entry yields
    /// <see langword="null"/>; every other entry must carry the first entry's full identity.
    /// </summary>
    /// <typeparam name="TChild">The related entity type.</typeparam>
    /// <param name="candidates">The rows the child query matched for this parent, in child-query order.</param>
    /// <param name="identity">The full-identity selector, or <see langword="null"/> for a keyless child (reference identity).</param>
    /// <param name="errorMessage">The deterministic rejection used when two distinct identities match.</param>
    /// <returns>The single related row, or <see langword="null"/>.</returns>
    /// <exception cref="InvalidOperationException">More than one distinct full identity matched.</exception>
    public static TChild? Resolve<TChild>(
        IReadOnlyList<TChild> candidates,
        Func<TChild, object?>? identity,
        string errorMessage)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (candidates.Count == 0)
            return default!;

        var first = candidates[0];
        if (identity is null)
            return first;

        var firstIdentity = identity(first);
        for (var i = 1; i < candidates.Count; i++)
        {
            var currentIdentity = identity(candidates[i]);
            if (!Equals(firstIdentity, currentIdentity))
                throw new InvalidOperationException(errorMessage);
        }

        return first;
    }

    /// <summary>
    /// Assigns the resolved reference to every parent. A read-only navigation can only be left untouched:
    /// when the resolved value already is the current one the assignment is a no-op, otherwise it fails
    /// closed before any parent is mutated. Every target is validated first.
    /// </summary>
    /// <typeparam name="TEntity">The parent entity type.</typeparam>
    /// <typeparam name="TChild">The related entity type.</typeparam>
    /// <param name="parents">The parents, in parent-query order.</param>
    /// <param name="resolved">The resolved child per parent (parallel to <paramref name="parents"/>).</param>
    /// <param name="getter">Reads the current navigation value.</param>
    /// <param name="setter">Writes the navigation value, or <see langword="null"/> when the member is read-only.</param>
    /// <param name="ownerName">The parent type name used in the rejection.</param>
    /// <param name="navigationName">The navigation member name used in the rejection.</param>
    /// <exception cref="NotSupportedException">A read-only navigation would have to be written.</exception>
    public static void Assign<TEntity, TChild>(
        IReadOnlyList<TEntity> parents,
        IReadOnlyList<TChild?> resolved,
        Func<TEntity, TChild?> getter,
        Action<TEntity, TChild?>? setter,
        string ownerName,
        string navigationName)
    {
        ArgumentNullException.ThrowIfNull(parents);
        ArgumentNullException.ThrowIfNull(resolved);
        ArgumentNullException.ThrowIfNull(getter);

        if (setter is null)
        {
            for (var i = 0; i < parents.Count; i++)
            {
                var current = getter(parents[i]);
                var next = resolved[i];
                if (next is null ? current is null : ReferenceEquals(current, next))
                    continue;

                throw new NotSupportedException(
                    $"Cannot load the reference navigation '{navigationName}' on '{ownerName}': " +
                    "the member is not settable, so the related row cannot be assigned. Expose it as a " +
                    "settable property or initialize it with the expected value.");
            }
        }

        if (setter is null)
            return;

        for (var i = 0; i < parents.Count; i++)
            setter(parents[i], resolved[i]);
    }
}

/// <summary>
/// The default <see cref="IEagerLoadSpec{TEntity}"/>: materializes the children of one parent type in
/// key chunks and stitches them onto the parents in memory. Created by the builder's
/// <c>LoadWith</c> modifier.
/// </summary>
/// <typeparam name="TEntity">The parent entity type.</typeparam>
/// <typeparam name="TChild">The child entity type.</typeparam>
/// <typeparam name="TKey">The key type shared by the two key selectors.</typeparam>
internal sealed class EagerLoadSpec<TEntity, TChild, TKey> : IEagerLoadSpec<TEntity>, IEagerSingleQueryStitch<TEntity>
    where TKey : notnull
{
    private const int KeyChunkSize = 1000;

    private readonly Func<TEntity, ICollection<TChild>> _collectionGetter;
    private readonly Action<TEntity, ICollection<TChild>>? _collectionSetter;
    private readonly Func<IDataContext, EntityBuilder<TChild>> _childQuery;
    private readonly Func<TEntity, TKey> _parentKey;
    private readonly Func<TChild, TKey> _childKey;
    private readonly Expression<Func<TEntity, ICollection<TChild>>> _collection;
    private readonly Expression<Func<TEntity, TKey>> _parentKeyExpression;
    private readonly Expression<Func<TChild, TKey>> _childKeyExpression;
    private readonly MethodInfo _containsMethod;
    private readonly MemberInfo? _member;
    private readonly MetadataEagerLoadKeyPlan<TEntity, TChild>? _metadataKey;
    private readonly string? _planShapeKey;

    // The child query is built at most once per data context: preparation asks for it to detect a
    // per-parent top-N and execution reuses the same builder (a test-only counter on the user's child
    // factory must therefore observe a single build). The memo is thread-safe so concurrent executions of
    // the same shareable builder observe one build and the specification carries no unsynchronized mutable
    // cache; it is keyed by the data context, so a different context resolves its own builder and no
    // builder is leaked from one context into another.
    private readonly ConditionalWeakTable<IDataContext, Lazy<EntityBuilder<TChild>>> _resolvedChildren = new();

    /// <summary>
    /// Initializes the specification, compiling the collection accessor, the two key selectors and the
    /// optional collection setter once.
    /// </summary>
    /// <param name="collection">The parent-side collection member to fill.</param>
    /// <param name="childQuery">The factory that builds the child query from a data context.</param>
    /// <param name="parentKey">The parent-side key selector.</param>
    /// <param name="childKey">The child-side key selector.</param>
    /// <param name="requestedMode">The <c>LoadWith</c> strategy argument; <see cref="EagerLoadMode.Default"/> means inherit.</param>
    /// <param name="metadataKey">
    /// The metadata-driven split key plan. When present, child acquisition uses the portable per-component
    /// predicate and the chunk policy that accounts for every key component; when absent, the legacy
    /// typed single-key behaviour is used unchanged.
    /// </param>
    /// <param name="planShapeKey">
    /// The canonical metadata plan identity when these explicit keys select exactly a declared 1:N
    /// relationship, or <see langword="null"/> to keep the legacy explicit-key plan identity. It affects
    /// only the plan key, never the generated SQL or the execution path.
    /// </param>
    public EagerLoadSpec(
        Expression<Func<TEntity, ICollection<TChild>>> collection,
        Func<IDataContext, EntityBuilder<TChild>> childQuery,
        Expression<Func<TEntity, TKey>> parentKey,
        Expression<Func<TChild, TKey>> childKey,
        EagerLoadMode requestedMode = EagerLoadMode.Default,
        MetadataEagerLoadKeyPlan<TEntity, TChild>? metadataKey = null,
        string? planShapeKey = null)
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(childQuery);
        ArgumentNullException.ThrowIfNull(parentKey);
        ArgumentNullException.ThrowIfNull(childKey);

        RequestedMode = requestedMode;
        _metadataKey = metadataKey;
        _planShapeKey = planShapeKey;
        _collectionGetter = InMemoryIrInterpreter.CreateFuncOrFallback<TEntity, ICollection<TChild>>(collection, "eager-collection");
        _childQuery = childQuery;
        _parentKey = InMemoryIrInterpreter.CreateFuncOrFallback<TEntity, TKey>(parentKey, "eager-key");
        _childKey = InMemoryIrInterpreter.CreateFuncOrFallback<TChild, TKey>(childKey, "eager-key");
        _collection = collection;
        _parentKeyExpression = parentKey;
        _childKeyExpression = childKey;
        _containsMethod = typeof(List<TKey>).GetMethod(nameof(List<TKey>.Contains))!;

        var body = collection.Body;
        while (body is UnaryExpression { NodeType: ExpressionType.Convert } unary)
            body = unary.Operand;

        if (body is MemberExpression member)
        {
            _member = member.Member;
            if (CanAssign(member.Member))
            {
                _collectionSetter = (entity, value) =>
                {
                    switch (member.Member)
                    {
                        case PropertyInfo writableProperty:
                            writableProperty.SetValue(entity, value);
                            break;
                        case FieldInfo writableField:
                            writableField.SetValue(entity, value);
                            break;
                    }
                };
            }
        }
    }

    /// <inheritdoc/>
    public MemberInfo? CollectionMember => _member;

    /// <inheritdoc/>
    public EagerLoadMode RequestedMode { get; }

    /// <inheritdoc/>
    public string ShapeKey =>
        "P=" + typeof(TEntity).FullName +
        ";C=" + typeof(TChild).FullName +
        ";M=" + (_member is null ? "-" : _member.DeclaringType?.FullName + "." + _member.Name) +
        ";K=" + typeof(TKey).FullName +
        ";PK=" + (JoinIntoSpecHelpers.TryResolveMemberName(_parentKeyExpression) ?? _parentKeyExpression.ToString()) +
        ";CK=" + (JoinIntoSpecHelpers.TryResolveMemberName(_childKeyExpression) ?? _childKeyExpression.ToString());

    /// <inheritdoc/>
    public string PlanShapeKey => _planShapeKey ?? ShapeKey;

    /// <inheritdoc/>
    IEagerLoadNodeSource IEagerLoadNodeSpec.ResolveChildNodeSource(IDataContext context)
        => ResolveChild(context);

    /// <inheritdoc/>
    bool IEagerLoadSpec<TEntity>.RequiresPerParentTopN(IDataContext context)
        => EntityBuilderEagerLoading.HasPerParentTopN(ResolveChild(context));

    /// <inheritdoc/>
    void IEagerLoadSpec<TEntity>.ValidatePerParentPaging(IDataContext context)
        => EntityBuilderEagerLoading.ValidatePerParentPagingChild(ResolveChild(context));

    /// <inheritdoc/>
    int IEagerLoadNodeSpec.SubtreeItemCount(IDataContext context)
        => EntityBuilderEagerLoading.SubtreeItemCount(this, context);

    /// <inheritdoc/>
    void IEagerSingleQueryStitch<TEntity>.StitchSingleQuery(
        IReadOnlyList<TEntity> parents,
        IReadOnlyList<object?> rows,
        IReadOnlyList<PropertyInfo> columns,
        int parentColumn,
        int childColumn,
        IDataContext context)
        => StitchSingleQueryCore(parents, rows, columns, parentColumn, childColumn, context);

    /// <inheritdoc/>
    EagerLoadSingleQueryPlan<TEntity> IEagerLoadSpec<TEntity>.PlanSingleQuery(IDataContext context, QueryFilterScope parentScope, int baseItemNumber, int parentItemNumber)
    {
        ArgumentNullException.ThrowIfNull(context);

        var child = ResolveChild(context);
        var nestedSpecs = ((IEagerLoadNodeSource)child).EagerLoadNodeSpecs;

        // A nested graph cannot be combined with a per-parent top-N child at this level: the ranked
        // child source has no per-level rendering. Fail closed instead of silently dropping the page or
        // the nested graph (#211).
        if (nestedSpecs is { Count: > 0 } && EntityBuilderEagerLoading.HasPerParentTopN(child))
            throw EntityBuilderEagerLoading.PerParentTopNNotSupported();

        if (nestedSpecs is not { Count: > 0 })
        {
            // Level one stays on the exact existing fold: one synthesized join, the child's own Where
            // folded in, and the per-parent paging derived source when the provider supports it.
            var flat = ((IEagerLoadSpec<TEntity>)this).ToJoinIntoSpec(context, parentScope, out var childSource);
            var flatJoin = EntityBuilderEagerLoading.BuildSingleQueryJoin(flat, childSource);
            flatJoin.EagerParentItemNumber = parentItemNumber;
            return new EagerLoadSingleQueryPlan<TEntity>(
                flat,
                [flatJoin],
                [typeof(TChild)]);
        }

        // Nested: the child's own nested declarations are supported, but any other child-query shape the
        // fold cannot render is still rejected here, before any SQL is built or executed.
        var unsupported = child.UnsupportedSingleQueryChildShapes();
        if (unsupported.Count > 0)
            throw new NotSupportedException(
                $"LoadWith with EagerLoadMode.SingleQuery cannot fold the child query's {string.Join(", ", unsupported)} into the join " +
                "predicate: only the child's own Where is supported. Remove the modifier or use split-query " +
                "loading (omit the SingleQuery mode), which honors every child-query shape.");

        var level1Source = child.ResolveSource() ?? context.GetFrom(typeof(TChild), null)
            ?? throw new BuildSqlCommandException(
                $"The single-query child source for type {typeof(TChild)} could not be resolved.");

        var level1 = new EagerLoadJoinIntoSpec<TEntity, TChild, TKey>(this, child.Condition, child.FilterScope);

        var level1Join = EntityBuilderEagerLoading.BuildSingleQueryJoin(level1, level1Source);
        level1Join.EagerParentItemNumber = parentItemNumber;
        var joins = new List<JoinExpression> { level1Join };
        var itemTypes = new List<Type> { typeof(TChild) };
        for (var i = 0; i < nestedSpecs.Count; i++)
        {
            // Each descendant is itself planned through the same seam, so a deeper level recurses and an
            // unexpressible descendant fails closed with the same rejection. The descendant's subtree
            // starts right after the items already laid out, and its first join's direct parent is this
            // node's own item, so a repeated CLR type resolves to the correct projection slot.
            var descendantBase = baseItemNumber + 1 + (itemTypes.Count - 1);
            var descendant = ((IEagerLoadSpec<TChild>)nestedSpecs[i]).PlanSingleQuery(context, child.FilterScope, descendantBase, baseItemNumber);
            joins.AddRange(descendant.Joins);
            itemTypes.AddRange(descendant.ItemTypes);
        }

        if (itemTypes.Count > JoinIntoProjectionFactory.MaxChildCount)
            throw new NotSupportedException(
                $"LoadWith with EagerLoadMode.SingleQuery supports at most {JoinIntoProjectionFactory.MaxChildCount} " +
                $"eager-loaded child collections per query, but the nested graph declares {itemTypes.Count}. " +
                "Declare a shallower graph or use split-query loading.");

        var nestedSpec = new EagerLoadNestedJoinIntoSpec<TEntity, TChild, TKey>(level1, this, itemTypes);
        return new EagerLoadSingleQueryPlan<TEntity>(nestedSpec, joins, itemTypes);
    }

    /// <summary>
    /// Builds the child query for <paramref name="context"/> once and returns it on every later call, so
    /// preparation (which detects a per-parent top-N) and execution share one built child builder. The
    /// per-context <see cref="Lazy{T}"/> memo is published thread-safely, so a concurrent execution of the
    /// same shareable builder never invokes the child factory twice and never observes a partially built
    /// child.
    /// </summary>
    /// <param name="context">The data context the child query is built from.</param>
    /// <returns>The reusable child builder.</returns>
    private EntityBuilder<TChild> ResolveChild(IDataContext context)
        => _resolvedChildren.GetValue(
            context,
            ctx => new Lazy<EntityBuilder<TChild>>(
                () => _childQuery(ctx),
                LazyThreadSafetyMode.ExecutionAndPublication)).Value;

    /// <summary>The parent-side collection selector, retained for the single-query join conversion.</summary>
    internal Expression<Func<TEntity, ICollection<TChild>>> CollectionExpression => _collection;

    /// <summary>The parent-side key selector, retained for the single-query join conversion.</summary>
    internal Expression<Func<TEntity, TKey>> ParentKeyExpression => _parentKeyExpression;

    /// <summary>The child-side key selector, retained for the single-query join conversion.</summary>
    internal Expression<Func<TChild, TKey>> ChildKeyExpression => _childKeyExpression;

    /// <summary>Returns the parent key value the grouping matches on.</summary>
    /// <param name="parent">The parent row.</param>
    /// <returns>The key value.</returns>
    internal object? ParentKeyOf(TEntity parent) => _parentKey(parent);

    /// <summary>
    /// Groups the denormalized <c>JoinInto</c> child rows by their key and assigns them onto the parents,
    /// deduplicating repeated <c>(parent, child)</c> pairs the cartesian join produces. Reuses the same
    /// grouping and assignment as the split loader, so the two modes share one stitching contract.
    /// </summary>
    /// <param name="parents">The deduplicated parents in first-occurrence order.</param>
    /// <param name="rows">The denormalized parent/child pairs in result order.</param>
    internal void AssignChildrenFromRows(IReadOnlyList<TEntity> parents, IReadOnlyList<(TEntity Parent, object? Child)> rows)
    {
        var grouped = new Dictionary<TKey, List<TChild>>();
        var seen = new HashSet<(object? ParentKey, object? ChildIdentity)>();
        var identity = JoinIntoSpecHelpers.BuildIdentitySelector<TChild>();

        foreach (var (parent, childValue) in rows)
        {
            if (childValue is not TChild child)
                continue;

            var childIdentity = identity is not null ? identity(child) : child;
            if (!seen.Add((_parentKey(parent), childIdentity)))
                continue;

            AddChildren(grouped, [child]);
        }

        Assign(parents, grouped);
    }

    /// <summary>
    /// Single-result-set assembly of this node (and, recursively, its descendants): reads this node's
    /// parent/child items out of the flattened projection, assigns the children with the section-7
    /// contract, then recurses into the child builder's own declarations with the children just
    /// materialized as the next level's parents (ancestor-composite identity by key). A null child item
    /// (an outer-join miss) or a null key never matches and never crashes.
    /// </summary>
    /// <param name="parents">The canonical parents of this level.</param>
    /// <param name="rows">The flattened denormalized rows.</param>
    /// <param name="columns">The <c>Item1..ItemN</c> accessors of the row projection.</param>
    /// <param name="parentColumn">The zero-based column holding this node's parent item.</param>
    /// <param name="childColumn">The zero-based column holding this node's own item.</param>
    /// <param name="context">The data context used to resolve descendant builders.</param>
    internal void StitchSingleQueryCore(
        IReadOnlyList<TEntity> parents,
        IReadOnlyList<object?> rows,
        IReadOnlyList<PropertyInfo> columns,
        int parentColumn,
        int childColumn,
        IDataContext context)
    {
        var children = AssignFromProjectionCollecting(parents, rows, columns, parentColumn, childColumn);

        var childSpecs = ((IEagerLoadNodeSource)ResolveChild(context)).EagerLoadNodeSpecs;
        if (childSpecs is not { Count: > 0 })
            return;

        var column = childColumn + 1;
        for (var i = 0; i < childSpecs.Count; i++)
        {
            var node = childSpecs[i];
            if (node is not IEagerSingleQueryStitch<TChild> descendant)
                throw new InvalidOperationException(
                    $"The declared eager-load node '{node.ShapeKey}' cannot be stitched from a single result set.");

            // A node's own slice starts one item after its parent's: the child item for a one-to-many or
            // nested declaration, the link item for a many-to-many declaration (which reads the child from
            // the next column of its own slice). The stride then advances over the whole slice plus the
            // descendants' subtrees, so a wide many-to-many slice never shifts a later sibling.
            descendant.StitchSingleQuery(children, rows, columns, childColumn, column, context);
            column += node.SubtreeItemCount(context);
        }
    }

    /// <summary>
    /// Reads this node's <c>(parent, child)</c> pairs out of the flattened projection, assigns them, and
    /// returns the distinct children (by their mapped identity, or reference when keyless) in
    /// first-occurrence order, so the caller can recurse into this node's own descendants.
    /// </summary>
    private IReadOnlyList<TChild> AssignFromProjectionCollecting(
        IReadOnlyList<TEntity> parents,
        IReadOnlyList<object?> rows,
        IReadOnlyList<PropertyInfo> columns,
        int parentColumn,
        int childColumn)
    {
        var pairs = new List<(TEntity Parent, object? Child)>(rows.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (row is null)
                continue;

            if (columns[parentColumn].GetValue(row) is not TEntity parent)
                continue;

            pairs.Add((parent, columns[childColumn].GetValue(row)));
        }

        AssignChildrenFromRows(parents, pairs);
        return CollectAssignedChildren(parents);
    }

    /// <summary>
    /// Returns the distinct children this node assigned to <paramref name="parents"/> (by reference for the
    /// usual reference-typed entities, or value equality otherwise), in assignment order, so the caller can
    /// recurse into this node's own descendants with exactly the instances now linked to the ancestors. A
    /// child key repeated under two different ancestors yields two instances and both are returned, so
    /// every ancestor's child receives its own descendants.
    /// </summary>
    private IReadOnlyList<TChild> CollectAssignedChildren(IReadOnlyList<TEntity> parents)
    {
        var seen = new HashSet<TChild>();
        var distinct = new List<TChild>();
        for (var i = 0; i < parents.Count; i++)
        {
            var collection = _collectionGetter(parents[i]);
            if (collection is null)
                continue;

            foreach (var child in collection)
            {
                if (seen.Add(child))
                    distinct.Add(child);
            }
        }

        return distinct;
    }

    /// <inheritdoc/>
    IJoinIntoSpec<TEntity> IEagerLoadSpec<TEntity>.ToJoinIntoSpec(IDataContext context, QueryFilterScope parentScope, out FromExpression childSource)
    {
        ArgumentNullException.ThrowIfNull(context);

        var child = ResolveChild(context);

        // Per-parent top-N on a SQL provider: the child's own Where, ordering and page bounds are
        // honored inside a ranked derived source the single-query join selects from, so the bounds apply
        // within each partition of the child key instead of globally. The in-memory provider has no SQL
        // window and keeps its existing rejection (the UnsupportedSingleQueryChildShapes path below),
        // matching the plan's "retain the existing in-memory rejection" rule.
        if (context.NeedMapping && EntityBuilderEagerLoading.HasPerParentTopN(child))
            return ToPerParentPagingJoinIntoSpec(context, parentScope, out childSource);

        var unsupported = child.UnsupportedSingleQueryChildShapes();
        if (unsupported.Count > 0)
            throw new NotSupportedException(
                $"LoadWith with EagerLoadMode.SingleQuery cannot fold the child query's {string.Join(", ", unsupported)} into the join " +
                "predicate: only the child's own Where is supported. Remove the modifier or use split-query " +
                "loading (omit the SingleQuery mode), which honors every child-query shape.");

        childSource = child.ResolveSource() ?? context.GetFrom(typeof(TChild), null)
            ?? throw new BuildSqlCommandException(
                $"The single-query child source for type {typeof(TChild)} could not be resolved.");

        return new EagerLoadJoinIntoSpec<TEntity, TChild, TKey>(this, child.Condition, child.FilterScope);
    }

    /// <summary>
    /// Builds the single-query join for a child that pages per parent. The child's own <c>Where</c>,
    /// ordering and <c>Limit</c>/<c>Offset</c>/<c>Page</c> are consumed by a ranked derived source
    /// (<c>row_number() over (partition by &lt;child key&gt; order by &lt;child order&gt;)</c> with the page
    /// bounds applied to each partition), reused through the same lowering the split loader uses. The
    /// derived command is marked embedded so its rendering drops the child's output <c>ORDER BY</c>,
    /// which a nested derived table cannot carry. The parent's global-query-filter scope is folded in
    /// exactly as the split loader does, so the two modes agree on filter semantics.
    /// </summary>
    /// <param name="context">The SQL data context used to build the child query.</param>
    /// <param name="parentScope">The parent command's global-query-filter scope.</param>
    /// <param name="childSource">Receives the ranked derived-table source of the joined child.</param>
    /// <returns>The join specification whose predicate is the key equality alone.</returns>
    private IJoinIntoSpec<TEntity> ToPerParentPagingJoinIntoSpec(IDataContext context, QueryFilterScope parentScope, out FromExpression childSource)
    {
        var child = BuildChild(context, parentScope);

        // The same fail-closed shape/ordering guard the split loader applies, so both eager modes reject
        // a child the ranked source cannot lower before any SQL is built.
        EntityBuilderEagerLoading.ValidatePerParentPagingChild(child);

        var command = child.ToCommand();
        command.From ??= context.GetFrom(typeof(TChild), null);
        command.PerParentPaging = true;
        command.PerParentPagingEmbedded = true;
        command.PerParentPartition = _childKeyExpression;
        childSource = new FromExpression(command);

        // The child's Where/order/paging and its global-filter scope are folded into the derived source,
        // so the join predicate is the key equality alone. A SubQuery join source never receives the
        // join-level filter injection (InjectJoinFilters returns early for it), so no child scope is
        // needed here.
        return new EagerLoadJoinIntoSpec<TEntity, TChild, TKey>(this, null, QueryFilterScope.None);
    }

    /// <summary>Whether the member can be assigned from a fresh list.</summary>
    private static bool CanAssign(MemberInfo member) => member switch
    {
        PropertyInfo property => property.CanWrite,
        FieldInfo field => !field.IsInitOnly,
        _ => false,
    };

    void IEagerLoadNodeSpec.DescribeSplitAccess(DataContext context, QueryFilterScope parentScope,
        List<EntityAccessRequirements?> requirements, CancellationToken cancellationToken)
        => EntityBuilderEagerLoading.DescribeSplitChild(context, BuildChild(context, parentScope), requirements, cancellationToken);

    void IEagerLoadSpec<TEntity>.Execute(IDataContext context, QueryFilterScope parentScope, IReadOnlyList<TEntity> parents,
        EntityAccessRequirements.Grant? accessGrant)
    {
        if (parents.Count == 0)
            return;

        // Resolve the scoped child builder once: the child query is built from it for every key chunk and
        // its own nested declarations are then executed against exactly the children this level loaded.
        var child = BuildChild(context, parentScope);
        var nested = ((IEagerLoadNodeSource)child).EagerLoadNodeSpecs is { Count: > 0 };
        List<TChild>? loaded = nested ? [] : null;
        Assign(parents, Load(child, parents, loaded, accessGrant));

        // Descendant orchestration: recurse into the child builder's own eager-load declarations with the
        // children just materialized as the next level's parents. A child with no nested declaration
        // allocates no child list and returns immediately, so level-one behavior is allocation-neutral.
        if (loaded is not null)
            EntityBuilderEagerLoading.ExecuteLoadedChildren(child, loaded, accessGrant);
    }

    async Task IEagerLoadSpec<TEntity>.ExecuteAsync(IDataContext context, QueryFilterScope parentScope, IReadOnlyList<TEntity> parents,
        CancellationToken cancellationToken, EntityAccessRequirements.Grant? accessGrant)
    {
        if (parents.Count == 0)
            return;

        var child = BuildChild(context, parentScope);
        var loaded = new List<TChild>();
        Assign(parents, await LoadAsync(child, parents, loaded, cancellationToken, accessGrant).ConfigureAwait(false));

        await EntityBuilderEagerLoading.ExecuteLoadedChildrenAsync(child, loaded, cancellationToken, accessGrant).ConfigureAwait(false);
    }

    private EntityBuilder<TChild> BuildChild(IDataContext context, QueryFilterScope parentScope)
        => ResolveChild(context).WithFilterScope(parentScope);

    /// <summary>
    /// Builds the child command for one key chunk. When the child query's own <c>Limit</c>/<c>Offset</c>/
    /// <c>Page</c> is present it is applied per parent: the command is marked
    /// <see cref="QueryCommand.PerParentPaging"/> and its child-key selector becomes the window
    /// partition, so the SQL builder lowers it to a ranked derived table whose page bounds apply inside
    /// each parent partition. The child builder is never mutated.
    /// </summary>
    private QueryCommand<TChild> BuildChildCommand(EntityBuilder<TChild> child, List<TKey> chunk)
    {
        var command = child.Where(BuildPredicate(chunk)).ToCommand();

        if (EntityBuilderEagerLoading.HasPerParentTopN(child))
        {
            // The in-memory provider has no SQL window and cannot apply a per-parent top-N; retain the
            // existing fail-closed rejection (this also covers the JoinInto+LoadWith path, which does not
            // mark the parent command for the preparation-time guard).
            if (!child.DataProvider.NeedMapping)
                throw EntityBuilderEagerLoading.PerParentTopNNotSupported();

            // The split loader shares the single-query path's fail-closed shape/ordering guard: the
            // ranked lowering renders only the child's own Where, ordering and page bounds, so any other
            // child shape (or an unordered page) must be rejected rather than silently dropped.
            EntityBuilderEagerLoading.ValidatePerParentPagingChild(child);

            command.PerParentPaging = true;
            command.PerParentPartition = _childKeyExpression;
        }

        return command;
    }

    /// <summary>
    /// Runs one child query per key chunk and returns the children grouped by their key, keeping the
    /// order the child query returned them in. Every loaded child is also appended to
    /// <paramref name="loaded"/>, so the caller can recurse into the child builder's own nested
    /// declarations with exactly this level's materialized children as the next level's parents.
    /// </summary>
    private Dictionary<TKey, List<TChild>> Load(EntityBuilder<TChild> child, IReadOnlyList<TEntity> parents,
        List<TChild>? loaded, EntityAccessRequirements.Grant? accessGrant)
    {
        if (_metadataKey is not null)
            return ToTyped(_metadataKey.Load(child, parents, loaded, accessGrant));

        var grouped = new Dictionary<TKey, List<TChild>>();
        foreach (var chunk in KeyChunks(parents))
        {
            var children = EntityBuilderEagerLoading.ReadSplit(BuildChildCommand(child, chunk), accessGrant);
            loaded?.AddRange(children);
            AddChildren(grouped, children);
        }

        return grouped;
    }

    /// <summary>Asynchronously runs one child query per key chunk and groups the children by their key.</summary>
    private async Task<Dictionary<TKey, List<TChild>>> LoadAsync(EntityBuilder<TChild> child, IReadOnlyList<TEntity> parents,
        List<TChild>? loaded, CancellationToken cancellationToken, EntityAccessRequirements.Grant? accessGrant)
    {
        if (_metadataKey is not null)
            return ToTyped(await _metadataKey.LoadAsync(child, parents, loaded, cancellationToken, accessGrant).ConfigureAwait(false));

        var grouped = new Dictionary<TKey, List<TChild>>();
        foreach (var chunk in KeyChunks(parents))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var children = await EntityBuilderEagerLoading.ReadSplitAsync(BuildChildCommand(child, chunk), accessGrant, cancellationToken).ConfigureAwait(false);
            loaded?.AddRange(children);
            AddChildren(grouped, children);
        }

        return grouped;
    }

    /// <summary>
    /// Re-keys the metadata plan's boxed grouping as the specification's key type. The metadata plan is
    /// only installed with <c>TKey = object</c>, so the cast is exact and the legacy typed path never
    /// passes through this conversion.
    /// </summary>
    private static Dictionary<TKey, List<TChild>> ToTyped(Dictionary<object, List<TChild>> source)
    {
        var grouped = new Dictionary<TKey, List<TChild>>(source.Count);
        foreach (var pair in source)
            grouped[(TKey)pair.Key] = pair.Value;

        return grouped;
    }

    /// <summary>
    /// Enumerates the distinct non-null parent keys in chunks of <see cref="KeyChunkSize"/>, preserving
    /// the parent order.
    /// </summary>
    private static IEnumerable<List<TKey>> KeyChunks(IReadOnlyList<TEntity> parents, Func<TEntity, TKey> parentKey)
    {
        var chunk = new List<TKey>();
        var seen = new HashSet<TKey>();
        foreach (var parent in parents)
        {
            var key = parentKey(parent);
            if (key is null || !seen.Add(key))
                continue;

            chunk.Add(key);
            if (chunk.Count == KeyChunkSize)
            {
                yield return chunk;
                chunk = [];
            }
        }

        if (chunk.Count > 0)
            yield return chunk;
    }

    private IEnumerable<List<TKey>> KeyChunks(IReadOnlyList<TEntity> parents) => KeyChunks(parents, _parentKey);

    /// <summary>Appends already loaded children to the group of their key; a null child key is ignored.</summary>
    internal void AddChildren(Dictionary<TKey, List<TChild>> grouped, List<TChild> children)
    {
        foreach (var child in children)
        {
            if (_metadataKey is not null && !_metadataKey.IsMatchableChild(child))
                continue;

            var key = _childKey(child);
            if (key is null)
                continue;

            if (!grouped.TryGetValue(key, out var items))
                grouped[key] = items = [];

            items.Add(child);
        }
    }

    /// <summary>Builds the child predicate <c>keys.Contains(childKey)</c> for one chunk.</summary>
    private Expression<Func<TChild, bool>> BuildPredicate(List<TKey> keys)
        => Expression.Lambda<Func<TChild, bool>>(
            Expression.Call(Expression.Constant(keys, typeof(List<TKey>)), _containsMethod, _childKeyExpression.Body),
            _childKeyExpression.Parameters[0]);

    /// <summary>
    /// Assigns the grouped children onto each parent: an existing (non-null) collection is cleared and
    /// refilled, otherwise a fresh list is set through the settable member. A read-only member whose
    /// value is null cannot be filled and is rejected. Every target is validated before any parent is
    /// mutated, so a read-only null member throws without leaving earlier parents partially populated.
    /// </summary>
    internal void Assign(IReadOnlyList<TEntity> parents, Dictionary<TKey, List<TChild>> grouped)
    {
        if (_collectionSetter is null)
        {
            foreach (var parent in parents)
            {
                if (_collectionGetter(parent) is null)
                    throw new NotSupportedException(
                        $"Cannot load the collection member '{_member?.Name}' on '{typeof(TEntity).Name}': " +
                        "its current value is null and the member is not settable. Expose it as a settable " +
                        "property/field or initialize it with an empty collection.");
            }
        }

        foreach (var parent in parents)
        {
            TKey key;
            if (_metadataKey is not null && !_metadataKey.IsMatchable(parent))
                key = default!;
            else
                key = _parentKey(parent);

            List<TChild>? children = null;
            if (key is not null)
                grouped.TryGetValue(key, out children);

            var target = _collectionGetter(parent);
            if (target is not null)
            {
                target.Clear();
                if (children is not null)
                {
                    foreach (var child in children)
                        target.Add(child);
                }

                continue;
            }

            _collectionSetter!(parent, children is null ? [] : new List<TChild>(children));
        }
    }
}

/// <summary>
/// Runs the eager-load specifications stored on an <see cref="EntityBuilder{TEntity}"/> after the
/// parent query has been materialized. The command terminal (<see cref="EntityBuilder{TEntity}.ToCommand"/>)
/// deliberately ignores the specifications, so the child query does not recurse into the parent's loader.
/// </summary>
internal static class EntityBuilderEagerLoading
{
    /// <summary>
    /// The number of flattened projection items a declared subtree contributes to the single-query result
    /// set (the node itself plus every descendant). It lays out the nested columns and fails closed before
    /// a graph exceeds the projection arity. Child factories resolve through the same per-context memo the
    /// loaders use, so no factory is invoked twice and no shared command is mutated.
    /// </summary>
    /// <param name="spec">The subtree root declaration.</param>
    /// <param name="context">The data context used to resolve child query builders.</param>
    /// <returns>The subtree item count (at least one).</returns>
    internal static int SubtreeItemCount(IEagerLoadNodeSpec spec, IDataContext context)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(context);

        // The node's own physical arity (one item, or link + child for a many-to-many declaration), then
        // every descendant's subtree exactly once.
        var count = spec.OwnItemCount;
        var children = spec.ResolveChildNodeSource(context).EagerLoadNodeSpecs;
        if (children is { Count: > 0 })
        {
            for (var i = 0; i < children.Count; i++)
                count += SubtreeItemCount(children[i], context);
        }

        return count;
    }

    /// <summary>
    /// Builds the single-query <c>JoinInto</c> clause for one declaration: the key predicate (with the
    /// child's own <c>Where</c> already folded in), the resolved child source, and the child's own
    /// selective filter scope. A per-parent paging child rendered as an embedded ranked derived source
    /// contributes its own ordered keys so the stitched children keep the child query's order.
    /// </summary>
    /// <typeparam name="TEntity">The parent entity type.</typeparam>
    /// <param name="spec">The declaration's join specification.</param>
    /// <param name="childSource">The resolved child source.</param>
    /// <param name="eagerOrdering">
    /// The child query's own ordering for a metadata-driven single-query join that carries an ordered
    /// child without an embedded per-parent page, or <see langword="null"/>. An embedded ranked source
    /// always wins: its order is the window's own.
    /// </param>
    /// <returns>The join clause.</returns>
    internal static JoinExpression BuildSingleQueryJoin<TEntity>(IJoinIntoSpec<TEntity> spec, FromExpression childSource, List<Sorting>? eagerOrdering = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(childSource);

        return new JoinExpression(spec.Predicate, spec.JoinType)
        {
            From = childSource,
            IsJoinInto = true,
            JoinIntoIdentity = spec.Identity,
            // The child query's own selective filter scope, independent of the parent's scope; an empty
            // scope is normalized to null (both mean "inherit").
            FilterScope = spec.ChildFilterScope.IsEmpty ? null : spec.ChildFilterScope,
            // A per-parent paging child is rendered as an embedded ranked derived source that cannot carry
            // its own ORDER BY; its ordered keys are appended to the pair command so the stitched children
            // keep the child query's order (resolved against this join alias). A metadata-driven join with
            // an ordered (unpaged) child carries the same rendering metadata.
            EagerPerParentOrdering = childSource.SubQuery is { PerParentPagingEmbedded: true } embeddedChild
                ? embeddedChild.Sorting
                : eagerOrdering is { Count: > 0 } ? [.. eagerOrdering] : null,
        };
    }

    /// <summary>Runs every load specification on <paramref name="builder"/> for the materialized parents.</summary>
    /// <typeparam name="TEntity">The parent entity type.</typeparam>
    /// <param name="builder">The builder that carries the specifications.</param>
    /// <param name="parents">The materialized parents, in parent-query order.</param>
    public static void Execute<TEntity>(EntityBuilder<TEntity> builder, IReadOnlyList<TEntity> parents)
    {
        var specs = builder.LoadSpecs;
        if (specs is not { Count: > 0 })
            return;

        // Validate the whole declared nested graph once, at the root of the split orchestration: a cyclic
        // declaration (which would recurse without limit) or a nested declaration whose explicit mode
        // conflicts with the graph-wide mode fails closed here, before any descendant command is built.
        // Building the graph resolves the child factories through the same per-context memo the loader uses,
        // so no factory is invoked twice and no shared command is mutated.
        EagerLoadGraph.Build(builder, builder.DataProvider);

        ExecuteLoadedChildren(builder, parents);
    }

    /// <summary>
    /// Runs the specifications carried by <paramref name="builder"/> over <paramref name="parents"/>. Used
    /// both for the root level and, recursively, for each descendant level, with the children loaded at the
    /// previous level as the parents. A builder with no specification or no parent is a no-op, so
    /// level-one behavior is unchanged when no nested declaration exists.
    /// </summary>
    /// <typeparam name="TEntity">The parent entity type.</typeparam>
    /// <param name="builder">The builder whose specifications run.</param>
    /// <param name="parents">The materialized parents for this level.</param>
    /// <param name="accessGrant">The split invocation's preflight authorization.</param>
    internal static void ExecuteLoadedChildren<TEntity>(EntityBuilder<TEntity> builder, IReadOnlyList<TEntity> parents,
        EntityAccessRequirements.Grant? accessGrant = null)
    {
        var specs = builder.LoadSpecs;
        if (specs is not { Count: > 0 })
            return;

        for (var i = 0; i < specs.Count; i++)
            specs[i].Execute(builder.DataProvider, builder.FilterScope, parents, accessGrant);
    }

    /// <summary>Asynchronously runs every load specification on <paramref name="builder"/>.</summary>
    /// <typeparam name="TEntity">The parent entity type.</typeparam>
    /// <param name="builder">The builder that carries the specifications.</param>
    /// <param name="parents">The materialized parents, in parent-query order.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <returns>A task that completes when every specification has finished.</returns>
    public static async Task ExecuteAsync<TEntity>(EntityBuilder<TEntity> builder, IReadOnlyList<TEntity> parents, CancellationToken cancellationToken)
    {
        var specs = builder.LoadSpecs;
        if (specs is not { Count: > 0 })
            return;

        // Same single-graph validation as the synchronous root (see <see cref="Execute{TEntity}"/>).
        EagerLoadGraph.Build(builder, builder.DataProvider);

        await ExecuteLoadedChildrenAsync(builder, parents, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Asynchronous counterpart of <see cref="ExecuteLoadedChildren{TEntity}"/>.</summary>
    /// <typeparam name="TEntity">The parent entity type.</typeparam>
    /// <param name="builder">The builder whose specifications run.</param>
    /// <param name="parents">The materialized parents for this level.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <returns>A task that completes when every specification has finished.</returns>
    /// <param name="accessGrant">The split invocation's preflight authorization.</param>
    internal static async Task ExecuteLoadedChildrenAsync<TEntity>(EntityBuilder<TEntity> builder, IReadOnlyList<TEntity> parents,
        CancellationToken cancellationToken, EntityAccessRequirements.Grant? accessGrant = null)
    {
        var specs = builder.LoadSpecs;
        if (specs is not { Count: > 0 })
            return;

        for (var i = 0; i < specs.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await specs[i].ExecuteAsync(builder.DataProvider, builder.FilterScope, parents, cancellationToken, accessGrant).ConfigureAwait(false);
        }
    }

    internal static void DescribeSplitChildren<TEntity>(DataContext context, EntityBuilder<TEntity> builder,
        List<EntityAccessRequirements?> requirements, CancellationToken cancellationToken)
    {
        EagerLoadGraph.Build(builder, context);
        DescribeChildren(context, builder, requirements, cancellationToken);
    }

    internal static void DescribeSplitChild<TEntity>(DataContext context, EntityBuilder<TEntity> child,
        List<EntityAccessRequirements?> requirements, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!ReferenceEquals(child.DataProvider, context))
            throw new UnauthorizedAccessException("Entity access denied: split source uses another data context.");
        var command = child.ToCommand();
        command.PrepareCommand(false, cancellationToken);
        requirements.Add(EntityAccessRequirements.ForQuery(command));
        DescribeChildren(context, child, requirements, cancellationToken);
    }

    private static void DescribeChildren<TEntity>(DataContext context, EntityBuilder<TEntity> builder,
        List<EntityAccessRequirements?> requirements, CancellationToken cancellationToken)
    {
        if (builder.LoadSpecs is { } specs)
            foreach (var spec in specs)
                spec.DescribeSplitAccess(context, builder.FilterScope, requirements, cancellationToken);
    }

    internal static List<TResult> ReadSplit<TResult>(QueryCommand<TResult> command, EntityAccessRequirements.Grant? accessGrant)
    {
        if (accessGrant is null)
            return command.ToList();
        var context = (DataContext)command.DataContext!;
        var prepared = context.PrepareTerminal(command, CancellationToken.None, null);
        return context.ReadAuthorizedList(prepared, accessGrant);
    }

    internal static Task<List<TResult>> ReadSplitAsync<TResult>(QueryCommand<TResult> command,
        EntityAccessRequirements.Grant? accessGrant, CancellationToken cancellationToken)
    {
        if (accessGrant is null)
            return command.ToListAsync(cancellationToken);
        var context = (DataContext)command.DataContext!;
        var prepared = context.PrepareTerminal(command, cancellationToken, null);
        return context.ReadAuthorizedListAsync(prepared, accessGrant, cancellationToken);
    }

    /// <summary>
    /// Whether <paramref name="child"/> requests a per-parent top-N (a child <c>Limit</c>/<c>Offset</c>/
    /// <c>Page</c>). Stated once and reused by the preparation-time marker
    /// (<see cref="EntityBuilderExtensions.MarkPerParentTopN"/>), the child loader and the <c>JoinInto</c>
    /// entry guard, so the three sites cannot drift apart.
    /// </summary>
    /// <typeparam name="TChild">The child entity type.</typeparam>
    /// <param name="child">The resolved child builder.</param>
    /// <returns><see langword="true"/> when the child query pages per parent.</returns>
    public static bool HasPerParentTopN<TChild>(EntityBuilder<TChild> child)
        => !child.Paging.IsEmpty;

    /// <summary>
    /// The rejection for a child query that requests a per-parent top-N. Shared so the child loader and
    /// the <c>JoinInto</c> entry guard report the identical message.
    /// </summary>
    /// <returns>The per-parent top-N rejection.</returns>
    internal static NotSupportedException PerParentTopNNotSupported() =>
        new("LoadWith cannot apply Limit/Offset/Page to a child query: a per-parent top-N requires " +
            "correlated execution, which is not supported. Remove the child paging or use an explicit " +
            "child query per parent.");

    /// <summary>
    /// Whether any eager-load declaration carried by the builder is the additive metadata-driven
    /// <c>LoadWith</c> form (as opposed to the legacy explicit-key specification). The in-memory provider
    /// has no SQL pipeline for the additive form, so construction rejects it by capability.
    /// </summary>
    /// <param name="specs">The builder's declarations, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when at least one declaration is metadata-driven.</returns>
    internal static bool HasMetadataEagerLoadSpec<TEntity>(IReadOnlyList<IEagerLoadSpec<TEntity>>? specs)
    {
        if (specs is null)
            return false;

        for (var i = 0; i < specs.Count; i++)
        {
            if (specs[i] is IMetadataEagerLoadSpec)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Rejects the additive metadata-driven <c>LoadWith</c> on a provider without a SQL pipeline. Called
    /// while the parent command is constructed, so the declaration fails before a command is returned,
    /// before any SQL is built and before a plan can be inserted; the legacy explicit-key form and the
    /// in-memory provider keep their existing behavior.
    /// </summary>
    /// <typeparam name="TEntity">The entity the builder queries.</typeparam>
    /// <param name="dataProvider">The provider that will execute the query.</param>
    /// <param name="specs">The builder's eager-load declarations, or <see langword="null"/>.</param>
    /// <exception cref="NotSupportedException">A metadata declaration is used on a non-SQL provider.</exception>
    internal static void EnsureMetadataEagerLoadSupported<TEntity>(
        IDataContext dataProvider,
        IReadOnlyList<IEagerLoadSpec<TEntity>>? specs)
    {
        if (dataProvider.NeedMapping == false && HasMetadataEagerLoadSpec(specs))
            throw MetadataEagerLoadNotSupported();
    }

    /// <summary>
    /// The rejection for the additive metadata-driven <c>LoadWith</c> on the in-memory provider: the form
    /// resolves a declared relationship into a SQL navigation, and the in-memory provider has no SQL
    /// pipeline. It is a capability rejection raised while the parent command is constructed — before any
    /// command exists and before any SQL is built or a plan is inserted — never a silent reinterpretation
    /// and never a mutation of the sticky <see cref="QueryCommand.Cache"/> flag.
    /// </summary>
    /// <returns>The SQL-only rejection.</returns>
    internal static NotSupportedException MetadataEagerLoadNotSupported() =>
        new("LoadWith(navigation) is SQL-only: the metadata-driven eager load resolves a declared " +
            "relationship into a SQL navigation, and the in-memory provider has no SQL pipeline for it. " +
            "Use the explicit-key LoadWith(collection, childQuery, parentKey, childKey) overload with the " +
            "in-memory provider, or run the query against a SQL provider.");

    /// <summary>
    /// Validates that <paramref name="child"/>, when it requests a per-parent top-N, can be lowered by
    /// the ranked child source (<c>row_number() over (partition by ... order by ...)</c>). That lowering
    /// renders only the child's own <c>Where</c>, ordering and page bounds, so every other child shape is
    /// rejected instead of being silently dropped, and an actual page without an ordering is rejected
    /// because the window would have no valid order. A non-paged child is a no-op. Shared by the split
    /// loader and the single-query join so the two modes cannot drift.
    /// </summary>
    /// <typeparam name="TChild">The child entity type.</typeparam>
    /// <param name="child">The resolved child builder.</param>
    /// <exception cref="NotSupportedException">
    /// The child pages per parent but carries an unsupported shape or no ordering.
    /// </exception>
    internal static void ValidatePerParentPagingChild<TChild>(EntityBuilder<TChild> child)
    {
        if (!HasPerParentTopN(child))
            return;

        // WITH TIES has no per-parent rendering: the ranked per-parent source keeps a fixed number of
        // rows per partition and cannot carry the tied-with-the-last-row semantics, so a child that
        // asks for both per-parent paging and WITH TIES fails closed here rather than silently
        // dropping the ties. Capability, not invalid input: NotSupportedException.
        if (child.Paging.HasWithTies)
            throw new NotSupportedException(
                "LoadWith cannot apply Limit/Offset/Page to a child query that also uses WithTies.");

        var unsupported = child.UnsupportedPerParentPagingChildShapes();
        if (unsupported.Count > 0)
            throw new NotSupportedException(
                $"LoadWith cannot apply Limit/Offset/Page to a child query that also carries " +
                $"{string.Join(", ", unsupported)}: the ranked per-parent paging source folds in only the " +
                "child's own Where and OrderBy. Remove the modifier or use an explicit child query per parent.");

        if (child.Sorting is not { Count: > 0 })
            throw new NotSupportedException(
                "LoadWith cannot apply Limit/Offset/Page to a child query without an OrderBy: a per-parent " +
                "page needs a window ordering, and a row_number() window with no OrderBy is invalid on " +
                "providers such as SQL Server. Add an OrderBy to the child query, or remove the child paging.");
    }

    /// <summary>
    /// Validates the eager-load specifications carried by a builder that is about to run its
    /// <c>JoinInto</c> path, <b>before</b> any command is built, prepared, cached or executed. An
    /// explicit <see cref="EagerLoadMode.Correlated"/> choice and a per-parent top-N child both have no
    /// implemented execution path, so they fail closed here instead of after the pair SQL ran or being
    /// silently reinterpreted. It resolves each load's child query to detect a per-parent top-N, so the
    /// child-query factory can run here (once per <c>(spec, context)</c>, memoized); it builds no command,
    /// writes no cache and never touches <see cref="QueryCommand.Cache"/>. A context-default
    /// <see cref="EagerLoadMode.Correlated"/> is
    /// ignored, because the <c>JoinInto</c> pair command is the fixed Single path and never resolves the
    /// context default.
    /// </summary>
    /// <typeparam name="TEntity">The parent entity type.</typeparam>
    /// <param name="builder">The builder about to execute its <c>JoinInto</c> path.</param>
    /// <param name="allowPerParentTopN">
    /// When <see langword="true"/>, a child <c>Limit</c>/<c>Offset</c>/<c>Page</c> is accepted: the split
    /// list terminal applies it per parent through the ranked child loader. The non-list terminals and
    /// the single-query path keep the default <see langword="false"/> and still fail closed.
    /// </param>
    /// <exception cref="NotSupportedException">
    /// An explicit <see cref="EagerLoadMode.Correlated"/> is requested, or a load's child query pages per
    /// parent (<c>Limit</c>/<c>Offset</c>/<c>Page</c>) when <paramref name="allowPerParentTopN"/> is
    /// <see langword="false"/>.
    /// </exception>
    public static void ValidateLoadWithForJoinInto<TEntity>(EntityBuilder<TEntity> builder, bool allowPerParentTopN = false)
    {
        // Same explicit-vs-default criterion as EntityBuilder<TEntity>.SingleQuery: the builder's
        // _eagerLoadMode is set only by an explicit LoadWith choice, so an inherited context-default
        // Correlated must not be rejected (or JoinInto + Default under that default would break).
        if (builder.Mode == EagerLoadMode.Correlated)
            throw EagerLoadResolver.CorrelatedNotSupported();

        if (builder.LoadSpecs is not { Count: > 0 } specs)
            return;

        if (allowPerParentTopN)
            return;

        for (var i = 0; i < specs.Count; i++)
        {
            if (specs[i].RequiresPerParentTopN(builder.DataProvider))
                throw PerParentTopNNotSupported();
        }
    }
}

/// <summary>
/// Adapts a split-query <see cref="EagerLoadSpec{TEntity, TChild, TKey}"/> to the single-query
/// <c>JoinInto</c> contract used by <c>EagerLoadMode.SingleQuery</c>: the <c>ON</c> predicate equates the two key
/// selectors and folds in the child query's own <c>Where</c> condition, re-rooted onto the child join
/// parameter, so a <c>LEFT JOIN</c> keeps childless parents while filtering the children. The grouping
/// and assignment delegate to the eager-load specification, so both modes share one stitching contract.
/// </summary>
/// <typeparam name="TEntity">The parent entity type.</typeparam>
/// <typeparam name="TChild">The child entity type.</typeparam>
/// <typeparam name="TKey">The key type shared by the two key selectors.</typeparam>
internal sealed class EagerLoadJoinIntoSpec<TEntity, TChild, TKey> : IJoinIntoSpec<TEntity>
    where TKey : notnull
{
    private readonly EagerLoadSpec<TEntity, TChild, TKey> _eager;
    private readonly Expression<Func<TEntity, TChild, bool>> _predicate;
    private readonly QueryFilterScope _childFilterScope;

    /// <summary>
    /// Initializes the specification, synthesizing the key-equality predicate and merging the optional
    /// child condition into it.
    /// </summary>
    /// <param name="eager">The split-query specification this single-query declaration mirrors.</param>
    /// <param name="childCondition">The child query's own <c>Where</c> condition, or <c>null</c> when it has none.</param>
    /// <param name="childFilterScope">The child query's selective global-query-filter scope.</param>
    public EagerLoadJoinIntoSpec(
        EagerLoadSpec<TEntity, TChild, TKey> eager,
        Expression<Func<TChild, bool>>? childCondition,
        QueryFilterScope childFilterScope)
    {
        ArgumentNullException.ThrowIfNull(eager);
        ArgumentNullException.ThrowIfNull(childFilterScope);
        _eager = eager;
        _childFilterScope = childFilterScope;

        var parentParameter = Expression.Parameter(typeof(TEntity), "p");
        var childParameter = Expression.Parameter(typeof(TChild), "c");

        var parentKey = JoinIntoSpecHelpers.ReplaceParameter(
            eager.ParentKeyExpression.Body, eager.ParentKeyExpression.Parameters[0], parentParameter);
        var childKey = JoinIntoSpecHelpers.ReplaceParameter(
            eager.ChildKeyExpression.Body, eager.ChildKeyExpression.Parameters[0], childParameter);

        Expression body = JoinIntoSpecHelpers.BuildKeyEquality(parentKey, childKey, typeof(TKey), "EagerLoadMode.SingleQuery");

        if (childCondition is not null)
        {
            var condition = JoinIntoSpecHelpers.ReplaceParameter(
                childCondition.Body, childCondition.Parameters[0], childParameter);
            body = Expression.AndAlso(body, condition);
        }

        _predicate = Expression.Lambda<Func<TEntity, TChild, bool>>(body, parentParameter, childParameter);
        CollectionProperty = JoinIntoSpecHelpers.TryResolveCollectionProperty(eager.CollectionExpression);
        Identity = new JoinIntoIdentity
        {
            ParentType = typeof(TEntity),
            ChildType = typeof(TChild),
            JoinType = JoinType.Left,
            CollectionMember = CollectionProperty is { } property ? $"{property.DeclaringType?.FullName}.{property.Name}" : null,
            KeyMembers =
            [
                JoinIntoSpecHelpers.TryResolveMemberName(eager.ChildKeyExpression) ?? eager.ChildKeyExpression.ToString(),
                JoinIntoSpecHelpers.TryResolveMemberName(eager.ParentKeyExpression) ?? eager.ParentKeyExpression.ToString(),
            ],
        };
    }

    /// <inheritdoc/>
    public JoinType JoinType => JoinType.Left;

    /// <inheritdoc/>
    public PropertyInfo? CollectionProperty { get; }

    /// <inheritdoc/>
    public LambdaExpression Predicate => _predicate;

    /// <inheritdoc/>
    public Type ChildEntityType => typeof(TChild);

    /// <inheritdoc/>
    public JoinIntoIdentity Identity { get; }

    /// <inheritdoc/>
    public QueryFilterScope ChildFilterScope => _childFilterScope;

    /// <inheritdoc/>
    public object? GetParentKey(TEntity parent) => _eager.ParentKeyOf(parent);

    /// <inheritdoc/>
    public void AssignChildren(IReadOnlyList<TEntity> parents, IReadOnlyList<(TEntity Parent, object? Child)> rows)
        => _eager.AssignChildrenFromRows(parents, rows);
}

/// <summary>
/// Single-query <see cref="IJoinIntoSpec{TEntity}"/> for a nested (level 2+) <c>LoadWith</c> graph. It
/// exposes the flattened projection item types of the whole subtree and assembles every level from the
/// one denormalized result set by delegating the recursive section-7 assembly to the level-one
/// <see cref="EagerLoadSpec{TEntity,TChild,TKey}"/>. The predicate, identity and child filter scope stay
/// the level-one declaration's, so the rendered join and the plan identity match the flat case.
/// </summary>
/// <typeparam name="TEntity">The root entity type.</typeparam>
/// <typeparam name="TChild">The level-one child entity type.</typeparam>
/// <typeparam name="TKey">The level-one key type.</typeparam>
internal sealed class EagerLoadNestedJoinIntoSpec<TEntity, TChild, TKey> : IJoinIntoSpec<TEntity>, IEagerSingleQueryStitch<TEntity>
    where TKey : notnull
{
    private readonly EagerLoadJoinIntoSpec<TEntity, TChild, TKey> _level1;
    private readonly EagerLoadSpec<TEntity, TChild, TKey> _eager;
    private readonly IReadOnlyList<Type> _itemTypes;

    /// <summary>Initializes the specification.</summary>
    /// <param name="level1">The level-one join specification that supplies the predicate/identity.</param>
    /// <param name="eager">The level-one eager-load specification that drives the recursive assembly.</param>
    /// <param name="itemTypes">The flattened projection item types of the whole subtree.</param>
    public EagerLoadNestedJoinIntoSpec(
        EagerLoadJoinIntoSpec<TEntity, TChild, TKey> level1,
        EagerLoadSpec<TEntity, TChild, TKey> eager,
        IReadOnlyList<Type> itemTypes)
    {
        ArgumentNullException.ThrowIfNull(level1);
        ArgumentNullException.ThrowIfNull(eager);
        ArgumentNullException.ThrowIfNull(itemTypes);
        _level1 = level1;
        _eager = eager;
        _itemTypes = itemTypes;
    }

    /// <inheritdoc/>
    public JoinType JoinType => _level1.JoinType;

    /// <inheritdoc/>
    public PropertyInfo? CollectionProperty => _level1.CollectionProperty;

    /// <inheritdoc/>
    public LambdaExpression Predicate => _level1.Predicate;

    /// <inheritdoc/>
    public Type ChildEntityType => _level1.ChildEntityType;

    /// <inheritdoc/>
    public IReadOnlyList<Type> ItemTypes => _itemTypes;

    /// <inheritdoc/>
    public JoinIntoIdentity Identity => _level1.Identity;

    /// <inheritdoc/>
    public QueryFilterScope ChildFilterScope => _level1.ChildFilterScope;

    /// <inheritdoc/>
    public object? GetParentKey(TEntity parent) => _level1.GetParentKey(parent);

    /// <inheritdoc/>
    public void AssignChildren(IReadOnlyList<TEntity> parents, IReadOnlyList<(TEntity Parent, object? Child)> rows)
        => _level1.AssignChildren(parents, rows);

    /// <inheritdoc/>
    void IEagerSingleQueryStitch<TEntity>.StitchSingleQuery(
        IReadOnlyList<TEntity> parents,
        IReadOnlyList<object?> rows,
        IReadOnlyList<PropertyInfo> columns,
        int parentColumn,
        int childColumn,
        IDataContext context)
        => _eager.StitchSingleQueryCore(parents, rows, columns, parentColumn, childColumn, context);
}

/// <summary>
/// One node of the declared finite nested eager-load graph: a declaration together with its
/// ancestor-composite identity (<c>L1 key + L2 key + ...</c>). Reference identity is never used; a node's
/// per-level segment is the structural fingerprint (<see cref="IEagerLoadNodeSpec.ShapeKey"/>) of its
/// declaration, so two structurally identical declarations are the same node.
/// </summary>
internal sealed class EagerLoadNode
{
    internal EagerLoadNode(IEagerLoadNodeSpec spec, EagerLoadNode? parent)
    {
        Spec = spec;
        Parent = parent;
        Segment = spec.ShapeKey;
        Path = parent is null ? [Segment] : [.. parent.Path, Segment];
        CompositeIdentity = string.Join("/", Path);
        Depth = Path.Count;
    }

    /// <summary>The declaration this node represents.</summary>
    public IEagerLoadNodeSpec Spec { get; }

    /// <summary>The ancestor node on the path to the graph root, or <c>null</c> for a top-level node.</summary>
    public EagerLoadNode? Parent { get; }

    /// <summary>This node's structural segment: the fingerprint of its declaration.</summary>
    public string Segment { get; }

    /// <summary>The ordered structural segments from the graph root to this node (its ancestor path).</summary>
    public IReadOnlyList<string> Path { get; }

    /// <summary>
    /// The ancestor-composite identity: the path segments joined in order (<c>L1 key + L2 key + ...</c>).
    /// Two nodes with equal identity occupy the same graph position.
    /// </summary>
    public string CompositeIdentity { get; }

    /// <summary>This node's depth from the graph root (a top-level node is depth 1).</summary>
    public int Depth { get; }

    /// <summary>Whether this is a top-level declaration (it has no ancestor).</summary>
    public bool IsRoot => Parent is null;
}

/// <summary>
/// The graph-wide execution context shared by every node of one eager-load graph: the single resolved
/// eager-load strategy (one mode for the whole graph) and the root's global-query-filter scope, inherited
/// by every descendant.
/// </summary>
/// <param name="Mode">The executable strategy resolved for the whole graph.</param>
/// <param name="FilterScope">The root builder's global-query-filter scope, inherited by every descendant.</param>
internal readonly record struct EagerLoadGraphContext(EagerLoadMode Mode, QueryFilterScope FilterScope);

/// <summary>
/// The declared finite nested eager-load graph normalized to the shared contract: the root nodes, the
/// flattened nodes with their ancestor-composite identities, and the graph-wide mode/filter context.
/// Built by <see cref="Build{TEntity}"/>; building validates the declaration and fails closed on a cyclic
/// graph or a nested mode that conflicts with the graph-wide mode. It builds no command, writes no cache
/// and never touches <see cref="QueryCommand.Cache"/>.
/// </summary>
internal sealed class EagerLoadGraph
{
    /// <summary>The empty graph: a builder that declares no eager loads.</summary>
    public static readonly EagerLoadGraph Empty = new([], [], new EagerLoadGraphContext(EagerLoadMode.Default, QueryFilterScope.None));

    private EagerLoadGraph(IReadOnlyList<EagerLoadNode> roots, IReadOnlyList<EagerLoadNode> nodes, EagerLoadGraphContext context)
    {
        Roots = roots;
        Nodes = nodes;
        Context = context;
    }

    /// <summary>The top-level nodes, in declaration order.</summary>
    public IReadOnlyList<EagerLoadNode> Roots { get; }

    /// <summary>Every node of the graph, in declaration order (pre-order).</summary>
    public IReadOnlyList<EagerLoadNode> Nodes { get; }

    /// <summary>The graph-wide mode/filter context.</summary>
    public EagerLoadGraphContext Context { get; }

    /// <summary>Whether the graph declares no eager loads.</summary>
    public bool IsEmpty => Nodes.Count == 0;

    /// <summary>The deepest node depth (0 for the empty graph; a top-level node is depth 1).</summary>
    public int MaxDepth
    {
        get
        {
            var max = 0;
            for (var i = 0; i < Nodes.Count; i++)
            {
                if (Nodes[i].Depth > max)
                    max = Nodes[i].Depth;
            }

            return max;
        }
    }

    /// <summary>Finds the node whose ancestor-composite identity equals <paramref name="compositeIdentity"/>.</summary>
    /// <param name="compositeIdentity">The ancestor-composite identity to look up.</param>
    /// <returns>The matching node, or <c>null</c> when the graph has none.</returns>
    public EagerLoadNode? Find(string compositeIdentity)
    {
        ArgumentNullException.ThrowIfNull(compositeIdentity);
        for (var i = 0; i < Nodes.Count; i++)
        {
            if (string.Equals(Nodes[i].CompositeIdentity, compositeIdentity, StringComparison.Ordinal))
                return Nodes[i];
        }

        return null;
    }

    /// <summary>
    /// Folds the graph's ancestor-composite identities into the plan-key shape, so two otherwise identical
    /// parent commands with different nested graphs cannot share a cached plan. It is the ready seam for
    /// the split/single execution units to key nested nodes into the plan cache.
    /// </summary>
    /// <returns>The structural shape over the node identities.</returns>
    public EagerLoadShape ToShape()
    {
        if (IsEmpty)
            return EagerLoadShape.Empty;

        var parts = new string[Nodes.Count];
        for (var i = 0; i < Nodes.Count; i++)
            parts[i] = Nodes[i].CompositeIdentity;

        return new EagerLoadShape(parts);
    }

    /// <summary>
    /// Normalizes the eager-load state declared on <paramref name="builder"/> into the shared nested-graph
    /// contract for <paramref name="context"/>. It resolves the single graph-wide mode through the shared
    /// <see cref="EagerLoadResolver"/> (never per node), inherits the root's filter scope, and recursively
    /// walks the declared child factories. A declaration whose ancestor-composite identity repeats (a
    /// cycle) or whose nested explicit mode conflicts with the graph-wide mode fails closed with
    /// <see cref="NotSupportedException"/> before any command is built.
    /// </summary>
    /// <typeparam name="TEntity">The root entity type.</typeparam>
    /// <param name="builder">The builder whose declarations are normalized.</param>
    /// <param name="context">The data context used to resolve child query builders.</param>
    /// <returns>The normalized graph, or <see cref="Empty"/> when the builder declares no eager loads.</returns>
    /// <exception cref="NotSupportedException">
    /// The declaration is cyclic, a nested declaration requests a conflicting explicit mode, or the shared
    /// resolver rejects the graph-wide mode (an explicit <see cref="EagerLoadMode.Correlated"/>).
    /// </exception>
    public static EagerLoadGraph Build<TEntity>(EntityBuilder<TEntity> builder, IDataContext context)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(context);

        var specs = ((IEagerLoadNodeSource)builder).EagerLoadNodeSpecs;
        if (specs is not { Count: > 0 })
            return Empty;

        // One mode for the whole graph: resolve it once through the shared T209 resolver, so an explicit
        // Correlated (or an undefined value) fails closed here exactly as it does during preparation.
        var mode = builder.ResolvedEagerLoadMode;
        var graphContext = new EagerLoadGraphContext(mode, builder.FilterScope);

        var roots = new List<EagerLoadNode>();
        var nodes = new List<EagerLoadNode>();
        var ancestorSegments = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < specs.Count; i++)
            AddNode(specs[i], parent: null, mode, ancestorSegments, nodes, roots, context);

        return new EagerLoadGraph(roots, nodes, graphContext);
    }

    private static void AddNode(
        IEagerLoadNodeSpec spec,
        EagerLoadNode? parent,
        EagerLoadMode graphMode,
        HashSet<string> ancestorSegments,
        List<EagerLoadNode> nodes,
        List<EagerLoadNode> roots,
        IDataContext context)
    {
        var segment = spec.ShapeKey;
        if (!ancestorSegments.Add(segment))
        {
            // A deterministic cycle guard, not a depth cap: the same structural node may not appear as its
            // own ancestor. The path identity repeats exactly when the declaration recurses into itself;
            // rejecting it here keeps the walk finite and stops an unbounded declaration before it can
            // recurse without limit.
            throw new NotSupportedException(
                "The declared eager-load graph is cyclic: the node '" + segment + "' appears again below " +
                "itself (its ancestor-composite identity repeats). Declare a finite acyclic graph; a " +
                "repeating node is rejected deterministically, not truncated by a depth limit.");
        }

        var node = new EagerLoadNode(spec, parent);
        nodes.Add(node);
        if (parent is null)
            roots.Add(node);

        var childSpecs = spec.ResolveChildNodeSource(context).EagerLoadNodeSpecs;
        if (childSpecs is { Count: > 0 })
        {
            for (var i = 0; i < childSpecs.Count; i++)
            {
                ValidateNodeMode(childSpecs[i], graphMode);
                AddNode(childSpecs[i], node, graphMode, ancestorSegments, nodes, roots, context);
            }
        }

        ancestorSegments.Remove(segment);
    }

    private static void ValidateNodeMode(IEagerLoadNodeSpec spec, EagerLoadMode graphMode)
    {
        var requested = spec.RequestedMode;
        if (requested == EagerLoadMode.Default)
            return;

        var resolved = EagerLoadResolver.Resolve(requested, graphMode);
        if (resolved != graphMode)
        {
            throw new NotSupportedException(
                "The declared eager-load graph mixes modes: the graph-wide mode is EagerLoadMode." +
                graphMode + " but a nested declaration requests EagerLoadMode." + requested +
                ", which resolves to EagerLoadMode." + resolved +
                ". One mode applies to the whole graph; remove the nested mode override.");
        }
    }
}
