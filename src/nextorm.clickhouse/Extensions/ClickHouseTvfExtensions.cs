using System.Linq.Expressions;
using NextORM.Core;

namespace NextORM.ClickHouse;

/// <summary>
/// Starts a typed query over ClickHouse <c>arrayJoin</c> used as a FROM source, so a standalone
/// captured array becomes one row per element without a table. Import <c>NextORM.ClickHouse</c> to
/// use it. The dialect checks feature support when it renders the query.
/// </summary>
public static class ClickHouseTvfExtensions
{
    /// <summary>Starts a query over ClickHouse <c>arrayJoin(array)</c> as a FROM source.</summary>
    /// <typeparam name="T">The corresponding array element type.</typeparam>
    /// <param name="dataSession">The context to execute against.</param>
    /// <param name="array">The SQL expression for <c>array</c>.</param>
    /// <returns>A builder for composing a query over the expanded elements.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dataSession"/> or <paramref name="array"/> is <see langword="null"/>.</exception>
    public static EntityBuilder<SqlFunctions.IArrayJoinRow<T>> FromArrayJoin<T>(
        this IDataSession dataSession,
        Expression<Func<T[]>> array)
    {
        ArgumentNullException.ThrowIfNull(dataSession);
        ArgumentNullException.ThrowIfNull(array);

        return FromCall<SqlFunctions.IArrayJoinRow<T>>(dataSession, () => SqlFunctions.ClickHouse.array_join_source<T>(default!), array);
    }

    private static EntityBuilder<TRow> FromCall<TRow>(
        IDataSession dataSession,
        Expression<Func<EntityBuilder<TRow>>> template,
        params LambdaExpression[] arguments)
    {
        // Preserve the original argument nodes so From can translate parameter markers
        // and captured values without invoking the argument lambdas.
        var call = (MethodCallExpression)template.Body;
        var nodes = new Expression[arguments.Length];
        for (var i = 0; i < nodes.Length; i++)
        {
            var argument = arguments[i];
            ArgumentNullException.ThrowIfNull(argument);
            nodes[i] = argument.Body;
        }

        return dataSession.From(Expression.Lambda<Func<EntityBuilder<TRow>>>(call.Update(call.Object, nodes)));
    }
}
