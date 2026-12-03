using System.Collections;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;

namespace NextORM.Core;

internal sealed record WebQueryOptions(string? Search, WebExpansion[] Expansions)
{
    internal static WebQueryOptions Empty { get; } = new(null, []);
}

internal sealed class WebDataContext(DataContextBuilder options, WebContext web) : SourceDataContext(options)
{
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
                : invocation.StreamProjection(selector.Fields, selector.Project, token);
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
        var children = Array.Empty<WebExpansion>();
        if (child is not null)
        {
            if (ValidateSource(child) != typeof(TChild) || child.Condition is not null || !child.Paging.IsEmpty
                || child.Sorting is { Length: > 0 } || child.CustomData is not (null or WebQueryOptions { Search: null }))
                throw new NotSupportedException("Nested OData LoadWith supports only further expansions.");
            children = (child.CustomData as WebQueryOptions)?.Expansions ?? [];
        }

        if (property.SetMethod is not { IsPublic: true }
            || (collection ? !property.PropertyType.IsAssignableFrom(typeof(List<TChild>)) : property.PropertyType != typeof(TChild)))
            throw new NotSupportedException($"OData expansion '{name}' requires an assignable writable navigation.");

        return new WebExpansion(property, name, web.Mapping(typeof(TChild)), children,
            collection ? static IList () => new List<TChild>() : null);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
            web.Dispose();
        base.Dispose(disposing);
    }
}
