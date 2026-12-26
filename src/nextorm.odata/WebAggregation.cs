using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

internal sealed class WebAggregation<TResult>
{
    private readonly WebContext _context;
    private readonly WebMapping _mapping;
    private readonly Expression? _condition;
    private readonly Paging _paging;
    private readonly LambdaExpression? _having;
    private readonly string? _order;
    private readonly bool? _useQueryBody;
    private readonly Func<System.Text.Json.JsonElement, TResult> _project;
    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);
    private readonly List<string> _keyOrder = [];
    private readonly Dictionary<string, string> _aggregates = new(StringComparer.Ordinal);

    internal WebAggregation(WebContext context, WebMapping mapping, QueryCommand command, LambdaExpression projection)
    {
        (_context, _mapping) = (context, mapping);
        // An inferred grouping (SelectGroup/SelectGroupHaving) was lowered into the effective state:
        // its keys replace the explicit GroupBy member and its effective HAVING already combines the
        // raw source Having with the contributed condition. Explicit queries keep the raw members.
        var effectiveKeys = command.EffectiveGroupingKeys;
        (_condition, _paging, _having) = (command.Condition, command.Paging,
            effectiveKeys is not null ? command.EffectiveHaving : command.Having);
        _useQueryBody = (command.CustomData as WebQueryOptions)?.UseQueryBody;
        if (effectiveKeys is not null)
        {
            // Constant-projection lowering requests DISTINCT over no keys; $apply has no distinct
            // transform, so reject here instead of materializing detail rows.
            if (command.EffectiveRequireDistinct && effectiveKeys.Count == 0)
                throw SourceDataContext.Unsupported();
            foreach (var key in effectiveKeys)
                AddKey(MappedField(key.Body, key.Parameters[0]));
        }
        else if (command.GroupBy is { } group)
        {
            var keys = group.Body is NewExpression composite ? composite.Arguments.AsEnumerable() : [group.Body];
            foreach (var key in keys)
                AddKey(MappedField(key, group.Parameters[0]));
            if (_keys.Count == 0)
                throw SourceDataContext.Unsupported();
        }
        _project = WebResult.BindProjection<TResult>(projection, expression => Bind(expression, projection.Parameters[0])
            ?? throw SourceDataContext.Unsupported());

        if (_having is { } having)
            _ = RenderHaving(having, register: true);
        if (command.Sorting is { Length: > 0 } sorting)
            _order = string.Join(',', sorting.Select(sort =>
            {
                if (sort is not { NullsPosition: NullsPosition.Default, SortExpression: LambdaExpression key })
                    throw SourceDataContext.Unsupported();
                var parameter = key.Parameters[0];
                var expression = WebCollectionOptions.SortKey(context, mapping, key, item => Bind(item, parameter));
                return sort.Direction == OrderDirection.Desc ? expression + " desc" : expression;
            }));
        _ = BuildRequest();
    }

    internal IAsyncEnumerable<TResult> Read(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var take = _paging.Limit == 0 ? (int?)null : _paging.Limit;
        return WebResult.Stream(_context, BuildRequest(), take,
            (row, _, _, _) => ValueTask.FromResult(_project(row)), token);
    }

    internal WebBatchRead BatchRead()
    {
        var request = BuildRequest(batch: true);
        var take = _paging.Limit == 0 ? (int?)null : _paging.Limit;
        return new(request, typeof(TResult), async (payload, budget, token) => await WebResult.Collect(
            _context, request, take, (item, _, _, _) => ValueTask.FromResult(_project(item)), token,
            initialPayload: payload, sharedBudget: budget).ConfigureAwait(false));
    }

    private WebReadRequest BuildRequest(bool batch = false)
    {
        var query = WebCollectionOptions.Translate(_context, _mapping, _condition, null, _paging, null);
        var aggregate = _aggregates.Count == 0 ? null :
            "aggregate(" + string.Join(',', _aggregates.Select(pair => pair.Key + " as " + pair.Value)) + ")";
        var apply = _keys.Count == 0 ? aggregate ?? throw SourceDataContext.Unsupported() :
            "groupby((" + string.Join(',', _keyOrder) + ")" + (aggregate is null ? ")" : "," + aggregate + ")");
        if (query.Filter is { } filter)
            apply = "filter(" + filter + ")/" + apply;
        if (_having is { } having)
            apply += "/filter(" + RenderHaving(having, register: false) + ")";

        var parameters = new List<string> { "$apply=" + Uri.EscapeDataString(apply) };
        if (_order is not null)
            parameters.Add("$orderby=" + Uri.EscapeDataString(_order));
        foreach (var (name, value) in query.Values())
            if (name is "top" or "skip" && value is not null)
                parameters.Add("$" + name + "=" + value);
        return _context.QueryRequest(_context.RequestUri(_mapping.Set), string.Join('&', parameters),
            _useQueryBody ?? (batch ? false : null));
    }

    private string RenderHaving(LambdaExpression having, bool register)
    {
        var parameter = having.Parameters[0];
        return new WebFilter(_context, _mapping, parameter, substitute: expression => Bind(expression, parameter, register))
            .Render(having.Body);
    }

    private string? Bind(Expression expression, ParameterExpression parameter, bool register = true)
    {
        if (expression is MemberExpression { Expression: var receiver, Member: PropertyInfo } && receiver == parameter)
        {
            var field = MappedField(expression, parameter);
            return _keys.Contains(field) ? field : throw SourceDataContext.Unsupported();
        }
        if (expression is not MethodCallExpression call || call.Method.DeclaringType != typeof(CommonFunctions))
            return null;

        var operand = call.Arguments.Count == 1 ? call.Arguments[0] : throw SourceDataContext.Unsupported();
        var method = call.Method.Name;
        if (method is "count_distinct" or "count_big_distinct" &&
            operand is NewArrayExpression { Expressions.Count: 1 } array)
            operand = array.Expressions[0];
        if (operand is UnaryExpression { NodeType: ExpressionType.Convert } conversion &&
            (Nullable.GetUnderlyingType(conversion.Type) == conversion.Operand.Type || conversion.Type == typeof(object)))
            operand = conversion.Operand;
        var aggregate = method switch
        {
            "count" or "count_big" when operand is NewArrayExpression { Expressions.Count: 0 } => "$count",
            "avg" => MappedField(operand, parameter) + " with average",
            "sum" or "min" or "max" => MappedField(operand, parameter) + " with " + call.Method.Name,
            "count_distinct" or "count_big_distinct" => MappedField(operand, parameter) + " with countdistinct",
            _ => throw SourceDataContext.Unsupported()
        };
        if (!_aggregates.TryGetValue(aggregate, out var alias))
        {
            if (!register)
                throw SourceDataContext.Unsupported();
            var index = _aggregates.Count;
            do
                alias = "NextormAggregate" + (index++).ToString(CultureInfo.InvariantCulture);
            while (_aggregates.ContainsValue(alias) || _mapping.Properties.Any(pair =>
                string.Equals(pair.Name, alias, StringComparison.OrdinalIgnoreCase)));
            _aggregates.Add(aggregate, alias);
        }
        return alias;
    }

    private void AddKey(string field)
    {
        if (_keys.Add(field))
            _keyOrder.Add(field);
    }

    private string MappedField(Expression expression, ParameterExpression parameter)
    {
        // Inferred grouping keys arrive boxed to object (SelectGroup wraps each key body in a
        // Convert); unwrap that box the same way aggregate operands are unwrapped in Bind.
        if (expression is UnaryExpression { NodeType: ExpressionType.Convert } conversion &&
            (Nullable.GetUnderlyingType(conversion.Type) == conversion.Operand.Type || conversion.Type == typeof(object)))
            expression = conversion.Operand;
        return expression is MemberExpression { Expression: var owner, Member: PropertyInfo property } &&
        owner == parameter && WebFilter.IsScalar(property.PropertyType)
            ? _mapping.Resolve(property).Name : throw SourceDataContext.Unsupported();
    }

    internal static bool HasAggregate(LambdaExpression? projection)
    {
        if (projection is null)
            return false;
        var finder = new AggregateFinder();
        finder.Visit(projection.Body);
        return finder.Found;
    }

    private sealed class AggregateFinder : ExpressionVisitor
    {
        internal bool Found { get; private set; }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Method.DeclaringType == typeof(CommonFunctions) &&
                node.Method.Name is "count" or "count_big" or "sum" or "avg" or "min" or "max" or "count_distinct" or "count_big_distinct")
                Found = true;
            return base.VisitMethodCall(node);
        }
    }
}
