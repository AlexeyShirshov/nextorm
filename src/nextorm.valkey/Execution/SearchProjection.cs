using System.Linq.Expressions;
using System.Reflection;
using NextORM.Core;

namespace NextORM.Valkey;

internal sealed class SearchProjection(BoundValkeyMapping mapping)
{
    private readonly List<(string Path, string Alias)> _returns = [];

    internal bool Scores { get; private set; }
    internal bool Distances { get; private set; }
    internal IReadOnlyList<(string Path, string Alias)> Returns => _returns.AsReadOnly();

    internal ValkeyFieldMapping Field(string name) => mapping.Fields.FirstOrDefault(f => f.PropertyName == name)
        ?? throw new NotSupportedException($"Valkey index '{mapping.IndexName}' has no mapping for property '{name}'.");

    internal Func<SearchRow, TResult> Bind<TResult>(Type entity, LambdaExpression? projection)
    {
        var row = Expression.Parameter(typeof(SearchRow));
        var body = projection?.Body;
        var result = body is null or ParameterExpression
            ? Entity(entity, row)
            : Project(body, row);
        return Expression.Lambda<Func<SearchRow, TResult>>(Expression.Convert(result, typeof(TResult)), row).Compile();
    }

    private Expression Project(Expression body, ParameterExpression row) => body switch
    {
        ConstantExpression => body,
        ParameterExpression entity => Entity(entity.Type, row),
        MemberExpression { Expression: ParameterExpression, Member: PropertyInfo property } => Column(property, row),
        MethodCallExpression { Method.DeclaringType: { } declaring, Method.Name: nameof(ValkeySearch.Score) }
            when declaring == typeof(ValkeySearch) => Score(row),
        MethodCallExpression { Method.DeclaringType: { } declaring, Method.Name: nameof(ValkeySearch.Distance) }
            when declaring == typeof(ValkeySearch) => Distance(row),
        MethodCallExpression { Method.DeclaringType: { } declaring, Method.Name: nameof(ValkeySearch.VectorDistance) } call
            when declaring == typeof(ValkeySearch) && call.Arguments is [ConstantExpression { Value: VectorDistanceMetric metric }]
                => Expression.Convert(Distance(row, metric), typeof(double?)),
        NewExpression ctor => ctor.Update(ctor.Arguments.Select(argument => Project(argument, row))),
        MemberInitExpression init => init.Update(
            (NewExpression)Project(init.NewExpression, row),
            init.Bindings.Select(binding => binding is MemberAssignment assignment
                ? Expression.Bind(binding.Member, Project(assignment.Expression, row))
                : throw Unsupported(body))),
        _ => throw Unsupported(body)
    };

    private Expression Entity(Type entity, ParameterExpression row)
    {
        var members = mapping.Fields.Select(f => f.PropertyName).ToList();
        if (mapping.KeyMode == ValkeyKeyMode.ReturnedKey)
            members.Add(mapping.KeyProperty!);
        var properties = members.Select(mapping.GetProperty);
        return Expression.MemberInit(Expression.New(entity),
            properties.Select(property => Expression.Bind(property, Column(property, row))));
    }

    private Expression Column(PropertyInfo property, ParameterExpression row)
    {
        Func<SearchRow, object?> read;
        if (mapping.KeyMode == ValkeyKeyMode.ReturnedKey && mapping.KeyProperty == property.Name)
            read = item => mapping.DecodeKey(item.Key);
        else
        {
            var field = Field(property.Name);
            mapping.ValidateProjection(field);
            if (!_returns.Any(pair => pair.Alias == field.Alias))
                _returns.Add((field.StoragePath, field.Alias));
            read = item => mapping.DecodeField(field,
                !item.Fields.TryGetValue(field.Alias, out var value) ? (ReadOnlyMemory<byte>?)null :
                value is byte[] raw ? new ReadOnlyMemory<byte>(raw) :
                    throw new InvalidDataException($"FT.SEARCH returned a non-bulk value for '{field.Alias}'."));
        }
        return Expression.Convert(Expression.Invoke(Expression.Constant(read), row), property.PropertyType);
    }

    private Expression Score(ParameterExpression row)
    {
        Scores = true;
        Func<SearchRow, double> read = item => item.Score
            ?? throw new InvalidDataException("FT.SEARCH omitted the requested relevance score.");
        return Expression.Invoke(Expression.Constant(read), row);
    }

    private Expression Distance(ParameterExpression row, VectorDistanceMetric? metric = null)
    {
        if (!Distances)
        {
            _returns.Add(("nextorm_distance", "nextorm_distance"));
            Distances = true;
        }
        double Read(SearchRow item)
        {
            if (!item.Fields.TryGetValue("nextorm_distance", out var value) || value is not byte[] bytes ||
                !double.TryParse(bytes, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var distance)
                || !double.IsFinite(distance))
                throw new InvalidDataException("FT.SEARCH omitted the requested vector distance.");

            // Valkey sorts by squared L2 or 1 - dot; these conversions preserve that ordering.
            return metric switch
            {
                VectorDistanceMetric.Euclidean when distance >= 0 => Math.Sqrt(distance),
                VectorDistanceMetric.Euclidean => throw new InvalidDataException("FT.SEARCH returned a negative squared Euclidean distance."),
                VectorDistanceMetric.DotProduct => distance - 1,
                _ => distance
            };
        }
        Func<SearchRow, double> read = Read;
        return Expression.Invoke(Expression.Constant(read), row);
    }

    private static NotSupportedException Unsupported(Expression body) =>
        new($"Valkey Search cannot translate projection '{body.NodeType}' to server fields.");
}
