using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Valkey;

internal sealed class SearchProjection(IValkeyMapping mapping)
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
        MemberExpression { Expression: ParameterExpression, Member: PropertyInfo property } => Column(property, row),
        MethodCallExpression { Method.DeclaringType: { } declaring, Method.Name: nameof(ValkeySearch.Score) }
            when declaring == typeof(ValkeySearch) => Score(row),
        MethodCallExpression { Method.DeclaringType: { } declaring, Method.Name: nameof(ValkeySearch.Distance) }
            when declaring == typeof(ValkeySearch) => Distance(row),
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
        var properties = members.Select(name => entity.GetProperty(name)
            ?? throw new InvalidOperationException($"Valkey mapping property '{name}' is missing."));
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

    private Expression Distance(ParameterExpression row)
    {
        Distances = true;
        _returns.Add(("nextorm_distance", "nextorm_distance"));
        Func<SearchRow, double> read = item =>
            item.Fields.TryGetValue("nextorm_distance", out var value) && value is byte[] bytes &&
            double.TryParse(bytes, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var distance)
            && double.IsFinite(distance)
                ? distance : throw new InvalidDataException("FT.SEARCH omitted the requested vector distance.");
        return Expression.Invoke(Expression.Constant(read), row);
    }

    private static NotSupportedException Unsupported(Expression body) =>
        new($"Valkey Search cannot translate projection '{body.NodeType}' to server fields.");
}
