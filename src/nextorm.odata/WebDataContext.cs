using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

internal sealed record WebQueryOptions(string? Search, WebExpansion[] Expansions, LambdaExpression[]? Fields = null,
    bool? UseQueryBody = null)
{
    internal static WebQueryOptions Empty { get; } = new(null, []);
}

internal sealed class WebDataContext(DataContextBuilder options, WebContext web) : SourceDataContext(options), ISourceReadBatch
{
    private static readonly MethodInfo BindBatchQueryMethod = typeof(WebDataContext)
        .GetMethod(nameof(BindBatchQuery), BindingFlags.NonPublic | BindingFlags.Instance)!;

    protected override bool SupportsGrouping => true;

    Task<BatchResult> ISourceReadBatch.ExecuteReadBatch(IReadOnlyList<BatchStepSpec> steps, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        var reads = new WebBatchRead[steps.Count];
        for (var i = 0; i < steps.Count; i++)
        {
            var command = steps[i].Query ?? throw new NotSupportedException("An OData batch accepts only read queries.");
            // Same lowering as the single-read path: an inferred grouping becomes effective state
            // before validation, so a batch step carries the keys the $apply translator consumes.
            command.TryLowerGroupingComponentsForSource();
            var entityType = ValidateSource(command);
            var resultType = command.ResultType ?? command.ProjectionExpression?.ReturnType ?? entityType;
            reads[i] = (WebBatchRead)BindBatchQueryMethod.MakeGenericMethod(entityType, resultType)
                .Invoke(this, BindingFlags.DoNotWrapExceptions, binder: null, [command], culture: null)!;
        }
        return web.ExecuteBatch(reads, cancellationToken);
    }

    private WebBatchRead BindBatchQuery<TEntity, TResult>(QueryCommand command) where TEntity : class, new()
    {
        if (command.CustomData is not (null or WebQueryOptions))
            throw Unsupported();
        var options = command.CustomData as WebQueryOptions;
        var projection = command.ProjectionExpression;
        var aggregate = projection?.Body as MethodCallExpression;
        var count = IsCount(aggregate);
        if (command.GroupBy is not null || command.EffectiveGroupingKeys is not null || !count && WebAggregation<TResult>.HasAggregate(projection))
        {
            if (projection is null || options?.Expansions.Length > 0 ||
                options?.Search is not null || options?.Fields is not null)
                throw Unsupported();
            return new WebAggregation<TResult>(web, web.Mapping(typeof(TEntity)), command, projection).BatchRead();
        }
        if (command.Having is not null || projection is not null && options?.Expansions.Length > 0 ||
            count && !command.Paging.IsEmpty)
            throw Unsupported();
        var query = web.From<TEntity>().WithCommand(command.Condition, command.Sorting?.ToArray(), command.Paging, options);
        if (count)
            return query.BatchCount<TResult>(aggregate!.Method.Name == "count_big");
        return query.BatchRead(projection is null ? default : query.BindProjection<TResult>(projection));
    }

    protected override IPreparedQueryCommand<TResult> PrepareRows<TEntity, TResult>(
        QueryCommand command, bool streaming, bool exists)
    {
        if (command.CustomData is not (null or WebQueryOptions))
            throw Unsupported();

        var webOptions = command.CustomData as WebQueryOptions;
        var query = web.From<TEntity>();
        var projection = command.ProjectionExpression;
        var aggregate = projection?.Body as MethodCallExpression;
        var count = IsCount(aggregate);
        if (command.GroupBy is not null || command.EffectiveGroupingKeys is not null || !count && WebAggregation<TResult>.HasAggregate(projection))
        {
            if (exists || projection is null || webOptions?.Expansions.Length > 0 ||
                webOptions?.Search is not null || webOptions?.Fields is not null)
                throw Unsupported();
            var aggregation = new WebAggregation<TResult>(web, web.Mapping(typeof(TEntity)), command, projection);
            return new SourcePreparedQueryCommand<TResult>(this, streaming, aggregation.Read);
        }
        if (command.Having is not null)
            throw Unsupported();
        if ((count && !command.Paging.IsEmpty) || ((count || exists) && webOptions?.Expansions.Length > 0))
            throw Unsupported();

        var condition = command.Condition;
        var sorting = command.Sorting?.ToArray();
        var paging = command.Paging;
        var selector = exists || count || projection is null ? default : query.BindProjection<TResult>(projection);
        if (selector.Project is not null && webOptions?.Expansions.Length > 0)
            throw Unsupported();

        // Check translation before returning a prepared command. Render again on execution so
        // repeated invocations see the current values of captured variables.
        _ = query.WithCommand(condition, sorting, paging, webOptions);
        return new SourcePreparedQueryCommand<TResult>(this, streaming, Read);

        IAsyncEnumerable<TResult> Read(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var invocation = query.WithCommand(condition, sorting, paging, webOptions);
            if (exists || count)
                return ReadScalar(invocation, token);
            return selector.Project is null
                ? invocation.StreamEntities<TResult>(token)
                : invocation.StreamProjection(selector.Fields, selector.Compute?.Invoke(), selector.Project, token);
        }

        async IAsyncEnumerable<TResult> ReadScalar(WebQuery<TEntity> invocation, [EnumeratorCancellation] CancellationToken token)
        {
            if (exists)
            {
                yield return (TResult)(object)await invocation.Any(token).ConfigureAwait(false);
                yield break;
            }
            yield return aggregate!.Method.Name == "count_big"
                ? (TResult)(object)await invocation.LongCount(token).ConfigureAwait(false)
                : (TResult)(object)await invocation.Count(token).ConfigureAwait(false);
        }
    }

    internal Task<(IReadOnlyList<TEntity> Rows, long TotalCount)> ReadWithCount<TEntity>(QueryCommand command,
        CancellationToken token) where TEntity : class, new()
    {
        if (ValidateSource(command) != typeof(TEntity) || command.ProjectionExpression is not null ||
            command.GroupBy is not null || command.Having is not null || command.CustomData is not (null or WebQueryOptions))
            throw Unsupported();
        return web.From<TEntity>().WithCommand(command.Condition, command.Sorting?.ToArray(), command.Paging,
            command.CustomData as WebQueryOptions).ToListWithCount(token);
    }

    internal override object AddExpansion<TChild>(object? options, LambdaExpression navigation,
        bool collection, Func<IDataContext, EntityBuilder<TChild>>? childQuery)
    {
        var child = childQuery is null ? null : (childQuery(this)
            ?? throw new InvalidOperationException("LoadWith child configuration returned no query.")).ToCommand();
        var expansion = Expansion<TChild>(navigation, collection, child);
        var webOptions = (WebQueryOptions?)options ?? WebQueryOptions.Empty;
        if (webOptions.Expansions.Any(item => item.Name == expansion.Name))
            throw new InvalidOperationException($"OData expansion '{expansion.Name}' was already requested.");

        return webOptions with { Expansions = [.. webOptions.Expansions, expansion] };
    }

    private WebExpansion Expansion<TChild>(LambdaExpression navigation, bool collection, QueryCommand? child)
    {
        if (navigation.Body is not MemberExpression member || member.Expression != navigation.Parameters[0])
            throw Unsupported();

        var (property, name) = web.Mapping(navigation.Parameters[0].Type).Resolve(member.Member);
        var mapping = web.Mapping(typeof(TChild));
        var children = Array.Empty<WebExpansion>();
        Func<WebCollectionOptions>? collectionOptions = null;
        string[]? fields = null;
        if (child is not null)
        {
            if (ValidateSource(child) != typeof(TChild) || child.ProjectionExpression is not null ||
                child.GroupBy is not null || child.Having is not null ||
                child.CustomData is not (null or WebQueryOptions))
                throw Unsupported();
            var options = child.CustomData as WebQueryOptions;
            if (options?.UseQueryBody is not null)
                throw new NotSupportedException("Set the OData request method on the parent LoadWith query.");
            var condition = child.Condition;
            var sorting = child.Sorting?.ToArray();
            var paging = child.Paging;
            if (!Translate().IsEmpty)
            {
                if (!collection)
                    throw new NotSupportedException("OData LoadWith query options require a collection navigation.");
                collectionOptions = Translate;
            }
            children = options?.Expansions ?? [];
            if (options?.Fields is { } selectors)
                fields = WebCollectionOptions.SelectFields(mapping, selectors);

            WebCollectionOptions Translate() => WebCollectionOptions.Translate(web, mapping, condition, sorting, paging, options?.Search);
        }

        if (property.SetMethod is not { IsPublic: true }
            || (collection ? !property.PropertyType.IsAssignableFrom(typeof(List<TChild>)) : property.PropertyType != typeof(TChild)))
            throw new NotSupportedException($"OData expansion '{name}' requires an assignable writable navigation.");

        return new WebExpansion(property, name, mapping, children,
            collection ? static IList () => new List<TChild>() : null, collectionOptions, fields);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
            web.Dispose();
        base.Dispose(disposing);
    }
}
