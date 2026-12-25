using System.Globalization;
using System.Linq.Expressions;

namespace NextORM.Core;

internal readonly record struct WebCollectionOptions(string? Filter, string? Search, string? Order, int? Skip, int? Take)
{
    internal bool IsEmpty => Filter is null && Search is null && Order is null && Skip is null && Take is null;

    internal IEnumerable<(string Name, string? Value)> Values()
    {
        yield return ("filter", Filter);
        yield return ("search", Search);
        yield return ("orderby", Order);
        yield return ("skip", Skip?.ToString(CultureInfo.InvariantCulture));
        yield return ("top", Take?.ToString(CultureInfo.InvariantCulture));
    }

    internal static WebCollectionOptions Translate(WebContext context, WebMapping mapping, Expression? predicate,
        Sorting[]? sorting, Paging paging, string? search)
    {
        var filter = predicate switch
        {
            null => null,
            LambdaExpression { Parameters.Count: 1 } condition =>
                new WebFilter(context, mapping, condition.Parameters[0]).Render(condition.Body),
            _ => throw SourceDataContext.Unsupported()
        };
        var order = sorting is { Length: > 0 } sorts ? string.Join(',', sorts.Select(sort =>
        {
            if (sort is not { NullsPosition: NullsPosition.Default, SortExpression: LambdaExpression key })
                throw SourceDataContext.Unsupported();
            var expression = SortKey(context, mapping, key);
            return sort.Direction == OrderDirection.Desc ? expression + " desc" : expression;
        })) : null;
        return new(filter, search, order, paging.Offset == 0 ? null : paging.Offset, paging.Limit == 0 ? null : paging.Limit);
    }

    internal static string SortKey(WebContext context, WebMapping mapping, LambdaExpression lambda,
        Func<Expression, string?>? substitute = null)
    {
        var body = lambda.Body is UnaryExpression { NodeType: ExpressionType.Convert, Type: var type, Method: null } box
            && type == typeof(object) ? box.Operand : lambda.Body;
        if (lambda.Parameters.Count != 1 || !WebFilter.IsScalar(body.Type))
            throw new NotSupportedException("Expected an OData scalar sort expression.");
        return new WebFilter(context, mapping, lambda.Parameters[0], substitute: substitute).Render(body);
    }

    internal static string[] SelectFields(WebMapping mapping, IEnumerable<LambdaExpression> selectors) =>
        selectors.Select(selector =>
        {
            var body = selector.Body is UnaryExpression { NodeType: ExpressionType.Convert, Method: null, Type: var type } box &&
                type == typeof(object) ? box.Operand : selector.Body;
            if (body is not MemberExpression member || member.Expression != selector.Parameters[0] ||
                !WebFilter.IsScalar(member.Type))
                throw new NotSupportedException("OData SelectFields requires mapped scalar properties.");
            return mapping.Resolve(member.Member).Name;
        }).Distinct(StringComparer.Ordinal).ToArray();

    internal static void ValidateNestedSearch(string expression)
    {
        var depth = 0;
        var quoted = false;
        for (var i = 0; i < expression.Length; i++)
        {
            var character = expression[i];
            if (quoted && character == '\\')
            {
                i++;
                continue;
            }
            if (character == '"')
                quoted = !quoted;
            else if (!quoted)
            {
                if (character == '(')
                    depth++;
                else if ((character == ')' && --depth < 0) || character == ';')
                    throw new ArgumentException("Invalid nested OData search expression.", nameof(expression));
            }
        }
        if (quoted || depth != 0)
            throw new ArgumentException("Invalid nested OData search expression.", nameof(expression));
    }
}
