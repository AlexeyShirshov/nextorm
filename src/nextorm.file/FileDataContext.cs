using System.Globalization;
using System.Linq.Expressions;

namespace NextORM.Core;

internal sealed class FileDataContext(DataContextBuilder options, FileContext file) : SourceDataContext(options)
{
    protected override IPreparedQueryCommand<TResult> PrepareRows<TEntity, TResult>(
        QueryCommand command, bool streaming, bool exists)
    {
        if (command.CustomData is not null)
            throw Unsupported();

        var query = file.From<TEntity>(EntityMetadataProvider);
        if (command.Condition is { } condition)
            query = query.Where((Expression<Func<TEntity, bool>>)condition);
        if (command.Sorting is { Length: > 0 } sorting)
            query = query.OrderBy(sorting);

        var paging = command.Paging;
        var projection = command.ProjectionExpression;
        var resultType = command.ResultType ?? typeof(TResult);
        var aggregate = projection?.Body as MethodCallExpression;
        var count = IsCount(aggregate);
        var average = aggregate?.Method.DeclaringType == typeof(CommonFunctions)
            && aggregate.Method.Name == nameof(CommonFunctions.avg) && aggregate.Arguments.Count == 1;
        Expression<Func<TEntity, TResult>>? select = null;
        Expression<Func<TEntity, decimal?>>? averageValue = null;
        if (average)
        {
            averageValue = Expression.Lambda<Func<TEntity, decimal?>>(
                Expression.Convert(aggregate!.Arguments[0], typeof(decimal?)), projection!.Parameters);
            FileScalarBinding.Validate(averageValue);
        }
        else if (!count && !exists && projection is not null)
        {
            select = Expression.Lambda<Func<TEntity, TResult>>(
                Expression.Convert(projection.Body, typeof(TResult)), projection.Parameters);
            FileScalarBinding.Validate(select);
        }

        return new SourcePreparedQueryCommand<TResult>(this, streaming,
            token => SourcePreparedQueryCommand<TResult>.FromSynchronous(Read, token), Read);

        IEnumerable<TResult> Read(CancellationToken token)
        {
            var rows = query.Stream(token).Skip(paging.Offset);
            if (paging.Limit > 0)
                rows = rows.Take(paging.Limit);

            if (exists)
                return [(TResult)(object)rows.Any()];
            if (count)
            {
                object value = aggregate!.Method.Name == "count" ? (object)rows.Count() : rows.LongCount();
                return [(TResult)value];
            }
            if (averageValue is not null)
            {
                var value = rows.Select(FileScalarBinding.Bind(averageValue, token).Compile()).Average();
                return value is null ? [] : [(TResult)Convert.ChangeType(value.Value,
                    Nullable.GetUnderlyingType(resultType) ?? resultType, CultureInfo.InvariantCulture)];
            }
            return select is null ? rows.Cast<TResult>() : rows.Select(FileScalarBinding.Bind(select, token).Compile());
        }
    }
}
