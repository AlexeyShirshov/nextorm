using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using NextORM.Core;

namespace NextORM.Valkey;

internal sealed class AggregateProjection(BoundValkeyMapping mapping)
{
    private readonly List<string> _load = [];
    private readonly List<string> _beforeGroup = [];
    private readonly List<string> _afterGroup = [];
    private readonly List<string> _keys = [];
    private readonly List<string> _reducers = [];
    private readonly Dictionary<(string Name, string? Input), string> _reducerAliases = [];
    private readonly HashSet<string> _aliases = new(mapping.Fields.Select(field => field.Alias), StringComparer.OrdinalIgnoreCase);
    private readonly List<Expression> _parameters = [];
    private bool _grouped;
    private int _nextAlias;

    internal static bool RequiresPipeline(QueryCommand query) =>
        query.GroupingList is { Length: > 0 } || query.EffectiveGroupingKeys is not null ||
        query.Having is not null || query.EffectiveHaving is not null ||
        query.Sorting is { Length: > 1 } ||
        query.Sorting is [var sort] && (sort.SortExpression is not { } order ||
         OrderKey(order) is not MemberExpression { Expression: ParameterExpression }) ||
        query.SelectList?.Any(column => PipelineProbe.Requires(column.Expression)) == true ||
        PipelineProbe.Requires(query.ProjectionExpression);

    internal static (Func<Func<Expression, object?>, IReadOnlyList<string>> BindStages,
        Func<IReadOnlyDictionary<string, object?>, TResult> Materialize) Bind<TResult>(
        QueryCommand query, BoundValkeyMapping mapping, int maxSortRows = 10_001)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxSortRows);
        var builder = new AggregateProjection(mapping);
        return builder.Build<TResult>(query, maxSortRows);
    }

    private (Func<Func<Expression, object?>, IReadOnlyList<string>>,
        Func<IReadOnlyDictionary<string, object?>, TResult>) Build<TResult>(QueryCommand query, int maxSortRows)
    {
        var projection = query.ProjectionExpression?.Body;
        var columns = query.SelectList;
        var having = query.EffectiveHavingMode switch
        {
            QueryPreparationHavingMode.Clear => null,
            QueryPreparationHavingMode.Replace => query.EffectiveHaving,
            _ => query.PreparedHaving ?? query.Having
        };
        _grouped = query.GroupingList is { Length: > 0 } || query.EffectiveGroupingKeys is not null ||
            PipelineProbe.ContainsReducer(projection) ||
            (columns?.Any(column => PipelineProbe.ContainsReducer(column.Expression)) ?? false) ||
            PipelineProbe.ContainsReducer(having) ||
            (query.Sorting?.Any(sort => PipelineProbe.ContainsReducer(sort.SortExpression)) ?? false);

        if (query.GroupingList is { } keys)
        {
            foreach (var key in keys)
            {
                // SelectGroup effective keys are object-valued selectors (Convert(member, object));
                // unwrap the boxing convert like OrderKey does for object-valued OrderBy selectors.
                var expression = OrderKey(key.Expression ?? throw Unsupported("empty grouping key"));
                if (expression is not MemberExpression { Expression: ParameterExpression } member)
                    throw Unsupported("grouping key must be a mapped property");
                var field = Field(member);
                if (field.Kind != ValkeyFieldKind.Numeric &&
                    field is not { Kind: ValkeyFieldKind.Tag, TagOptions: { MultiValue: false } })
                    throw Unsupported("grouping key must be a scalar NUMERIC or TAG field");
                var reference = Load(field);
                if (!_keys.Contains(reference))
                    _keys.Add(reference);
            }
        }

        var row = Expression.Parameter(typeof(IReadOnlyDictionary<string, object?>), "row");
        var outputs = new List<string?>();
        var slot = 0;
        Expression Project(Expression expression)
        {
            if (expression is NewExpression ctor)
                return ctor.Update(ctor.Arguments.Select(Project));
            if (expression is MemberInitExpression init)
                return init.Update((NewExpression)Project(init.NewExpression), init.Bindings.Select(binding =>
                    binding is MemberAssignment assignment
                        ? Expression.Bind(binding.Member, Project(assignment.Expression))
                        : throw Unsupported("non-assignment projection binding")));

            var prepared = columns is not null && slot < columns.Length ? columns[slot].Expression : null;
            slot++;
            var leaf = prepared is not null && prepared.Type == expression.Type ? prepared : expression;
            var address = ProjectLeaf(Body(leaf), expression.Type, row, out var output);
            outputs.Add(output);
            return address;
        }

        Expression result;
        if (projection is null or ParameterExpression)
        {
            if (_grouped)
                throw Unsupported("aggregate pipeline cannot materialize this entity projection");
            var entity = query.EntityType ?? throw Unsupported("missing entity type");
            var members = mapping.Fields.Select(field => field.PropertyName);
            if (mapping.KeyMode == ValkeyKeyMode.ReturnedKey)
                members = members.Append(mapping.KeyProperty!);
            result = Expression.MemberInit(Expression.New(entity), members.Select(name =>
            {
                var property = mapping.GetProperty(name);
                return Expression.Bind(property, ProjectLeaf(Expression.Property(Expression.Parameter(entity), property),
                    property.PropertyType, row, out _));
            }));
        }
        else
            result = Project(projection);

        var filter = having is null ? null : Render(Body(having), afterGroup: true, predicate: true);
        var sorting = new List<string>();
        foreach (var sort in query.Sorting ?? [])
        {
            if (sort.NullsPosition != default)
                throw Unsupported("explicit null ordering");
            string reference;
            if (sort.ColumnIndex is { } index)
                reference = index >= 0 && index < outputs.Count && outputs[index] is { } output
                    ? output : throw Unsupported("unavailable aggregate sorting ordinal");
            else
            {
                var expression = OrderKey(sort.SortExpression ?? sort.PreparedExpression ??
                    throw Unsupported("missing sorting expression"));
                reference = expression is MemberExpression { Expression: ParameterExpression } member
                    ? Reference(Field(member), afterGroup: true)
                    : Render(expression, afterGroup: true, predicate: false);
                if (!reference.StartsWith('@'))
                    reference = Apply(_afterGroup, reference);
            }
            sorting.Add(reference);
            sorting.Add(sort.Direction.ToString() is "Desc" or "Descending" ? "DESC" : "ASC");
        }

        var stages = new List<string>();
        if (_load.Count > 0)
            stages.AddRange(["LOAD", Count(_load.Count), .. _load]);
        stages.AddRange(_beforeGroup);
        if (_grouped)
        {
            stages.AddRange(["GROUPBY", Count(_keys.Count), .. _keys]);
            stages.AddRange(_reducers);
        }
        if (filter is not null)
            stages.AddRange(["FILTER", filter]);
        stages.AddRange(_afterGroup);
        if (sorting.Count > 0)
            stages.AddRange(["SORTBY", Count(sorting.Count), .. sorting, "MAX", Count(maxSortRows)]);

        var template = Array.AsReadOnly(stages.ToArray());
        var parameters = _parameters.ToArray();
        IReadOnlyList<string> BindStages(Func<Expression, object?> read)
        {
            if (parameters.Length == 0)
                return template;
            var values = Array.ConvertAll<Expression, object>(parameters, parameter => Number(read(parameter)));
            return Array.AsReadOnly(template.Select(token => string.Format(CultureInfo.InvariantCulture, token, values)).ToArray());
        }

        return (BindStages, Expression.Lambda<Func<IReadOnlyDictionary<string, object?>, TResult>>(
            Expression.Convert(result, typeof(TResult)), row).Compile());
    }

    private Expression ProjectLeaf(Expression expression, Type type, ParameterExpression row, out string? output)
    {
        if (expression is ConstantExpression constant)
        {
            output = null;
            return constant;
        }

        Func<IReadOnlyDictionary<string, object?>, object?> read;
        if (expression is MemberExpression { Expression: ParameterExpression } member)
        {
            if (!_grouped && mapping.KeyMode == ValkeyKeyMode.ReturnedKey && member.Member.Name == mapping.KeyProperty)
            {
                output = null;
                if (!_load.Contains("@__key"))
                    _load.Add("@__key");
                read = values => mapping.DecodeKey(RawField(values, "__key") ??
                    throw new InvalidDataException("Missing FT.AGGREGATE document key."));
            }
            else
            {
                var field = Field(member);
                var reference = Reference(field, afterGroup: true);
                output = reference;
                var alias = reference[1..];
                read = values => DecodeField(values, alias, field);
            }
        }
        else
        {
            if (!Numeric(type))
                throw Unsupported("computed projection must be numeric");
            var reference = Render(expression, afterGroup: true, predicate: false);
            output = reference.StartsWith('@') ? reference : Apply(_afterGroup, reference);
            var alias = output[1..];
            read = values => ReadNumeric(values, alias, type);
        }

        return Expression.Convert(Expression.Invoke(Expression.Constant(read), row), type);
    }

    private string Render(Expression expression, bool afterGroup, bool predicate)
    {
        if (!predicate && !Numeric(expression.Type))
            throw Unsupported("expected a numeric expression");
        return expression switch
        {
            ConstantExpression constant => Number(constant.Value),
            MemberExpression { Expression: ParameterExpression } member =>
                Reference(Field(member), afterGroup, numeric: true),
            MemberExpression member when IsCapture(member) => Parameter(member),
            MethodCallExpression call when afterGroup && ReducerName(call) is { } name => Reduce(call, name),
            UnaryExpression { NodeType: ExpressionType.Negate, Method: null } unary =>
                $"(-{Render(unary.Operand, afterGroup, predicate: false)})",
            UnaryExpression { NodeType: ExpressionType.Not, Method: null } unary when predicate =>
                $"(!{Render(unary.Operand, afterGroup, predicate: true)})",
            UnaryExpression { NodeType: ExpressionType.Convert, Method: null } unary
                when Numeric(unary.Operand.Type) && PreservesNumber(unary.Operand.Type, unary.Type) =>
                Render(unary.Operand, afterGroup, predicate: false),
            BinaryExpression binary when binary.Method is null || binary.Method.DeclaringType == typeof(decimal) =>
                RenderBinary(binary, afterGroup, predicate),
            _ => throw Unsupported(expression.NodeType.ToString())
        };
    }

    private string RenderBinary(BinaryExpression binary, bool afterGroup, bool predicate)
    {
        var op = binary.NodeType switch
        {
            ExpressionType.Add => "+",
            ExpressionType.Subtract => "-",
            ExpressionType.Multiply => "*",
            ExpressionType.Divide when Type.GetTypeCode(Nullable.GetUnderlyingType(binary.Type) ?? binary.Type)
                is TypeCode.Double or TypeCode.Single or TypeCode.Decimal => "/",
            ExpressionType.Equal when predicate => "==",
            ExpressionType.NotEqual when predicate => "!=",
            ExpressionType.LessThan when predicate => "<",
            ExpressionType.LessThanOrEqual when predicate => "<=",
            ExpressionType.GreaterThan when predicate => ">",
            ExpressionType.GreaterThanOrEqual when predicate => ">=",
            ExpressionType.AndAlso when predicate => "&&",
            ExpressionType.OrElse when predicate => "||",
            _ => throw Unsupported(binary.NodeType.ToString())
        };
        var logical = binary.NodeType is ExpressionType.AndAlso or ExpressionType.OrElse;
        return $"({Render(binary.Left, afterGroup, logical)} {op} {Render(binary.Right, afterGroup, logical)})";
    }

    private string Reduce(MethodCallExpression call, string name)
    {
        string? input = null;
        if (name == "COUNT")
        {
            if (call.Arguments is [NewArrayExpression { Expressions: [var value] }])
            {
                var argument = value is UnaryExpression { NodeType: ExpressionType.Convert, Type: { } boxed } convert &&
                    boxed == typeof(object) ? convert.Operand : value;
                if (argument is not MemberExpression { Expression: ParameterExpression } member ||
                    Field(member).NullSemantics != ValkeyNullSemantics.Required ||
                    Nullable.GetUnderlyingType(argument.Type) is not null)
                    throw Unsupported("COUNT(field) requires one non-null mapped property");
            }
            else if (call.Arguments is not [] and not [NewArrayExpression { Expressions.Count: 0 }])
                throw Unsupported("COUNT modifier");
        }
        else
        {
            if (call.Arguments is not [var argument])
                throw Unsupported("reducer accepts exactly one numeric value");
            input = Render(argument, afterGroup: false, predicate: false);
            if (!input.StartsWith('@'))
                input = Apply(_beforeGroup, input);
        }

        if (_reducerAliases.TryGetValue((name, input), out var existing))
            return existing;
        var alias = Alias();
        _reducers.AddRange(input is null ? ["REDUCE", name, "0", "AS", alias] : ["REDUCE", name, "1", input, "AS", alias]);
        var reference = "@" + alias;
        _reducerAliases.Add((name, input), reference);
        return reference;
    }

    private ValkeyFieldMapping Field(MemberExpression member) =>
        mapping.Fields.FirstOrDefault(field => field.PropertyName == member.Member.Name)
        ?? throw Unsupported($"unmapped property '{member.Member.Name}'");

    private string Reference(ValkeyFieldMapping field, bool afterGroup, bool numeric = false)
    {
        if (numeric && (field.Kind != ValkeyFieldKind.Numeric || field.Converter is not null ||
            field.NullSemantics != ValkeyNullSemantics.Required))
            throw Unsupported("numeric expressions require non-null, unconverted NUMERIC fields");
        if (!afterGroup || !_grouped)
            return Load(field);
        var reference = "@" + ValkeyGrammar.FieldName(field.Alias);
        return _keys.Contains(reference) ? reference : throw Unsupported("ungrouped field reference after GROUPBY");
    }

    private string Load(ValkeyFieldMapping field)
    {
        mapping.ValidateProjection(field);
        if (field.Kind == ValkeyFieldKind.Vector || field.Alias.Equals("__key", StringComparison.OrdinalIgnoreCase))
            throw Unsupported("vector payload or reserved aggregate field");
        var reference = "@" + ValkeyGrammar.FieldName(field.Alias);
        if (!_load.Contains(reference))
            _load.Add(reference);
        return reference;
    }

    private string Apply(List<string> stages, string expression)
    {
        var alias = Alias();
        stages.AddRange(["APPLY", expression, "AS", alias]);
        return "@" + alias;
    }

    internal static Expression OrderKey(Expression expression)
    {
        // Core's object-valued OrderBy/grouping selectors box value-type members
        // (SelectGroup wraps each inferred key in Convert(member, object)).
        var body = Body(expression);
        while (body is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } conversion
            && conversion.Type == typeof(object))
            body = conversion.Operand;
        return body;
    }

    private string Alias()
    {
        string alias;
        do
            alias = "nextorm_aggregate_" + Count(_nextAlias++);
        while (!_aliases.Add(alias));
        return alias;
    }

    private string Parameter(Expression expression)
    {
        var token = "{" + Count(_parameters.Count) + "}";
        _parameters.Add(expression);
        return token;
    }

    private static bool IsCapture(Expression expression) => expression is ConstantExpression ||
        expression is MemberExpression { Member: FieldInfo, Expression: { } owner } && IsCapture(owner);

    private object? DecodeField(IReadOnlyDictionary<string, object?> row, string alias, ValkeyFieldMapping field)
    {
        // FT.AGGREGATE names loaded/grouped plain-field outputs by storage path (Hash field name or
        // JSON path), not by index alias; provider AS aliases are returned verbatim. Resolve the
        // plain field by path first, keeping the alias as a fallback for alternate transports.
        var raw = RawField(row, row.ContainsKey(field.StoragePath) ? field.StoragePath : alias);
        if (mapping.StorageKind == ValkeyStorageKind.Json && raw is { } bytes &&
            field.Kind is ValkeyFieldKind.Tag or ValkeyFieldKind.Text)
            return mapping.DecodeAggregateText(field, bytes);
        return mapping.DecodeField(field, raw);
    }

    private static ReadOnlyMemory<byte>? RawField(IReadOnlyDictionary<string, object?> row, string alias)
    {
        if (!row.TryGetValue(alias, out var value) || value is null)
            return null;
        return value switch
        {
            byte[] bytes => bytes,
            string text => Encoding.UTF8.GetBytes(text),
            long number => Encoding.UTF8.GetBytes(Count(number)),
            int number => Encoding.UTF8.GetBytes(Count(number)),
            double number when double.IsFinite(number) => Encoding.UTF8.GetBytes(ValkeyGrammar.Number(number)),
            float number when float.IsFinite(number) => Encoding.UTF8.GetBytes(ValkeyGrammar.Number(number)),
            decimal number => Encoding.UTF8.GetBytes(number.ToString(CultureInfo.InvariantCulture)),
            bool boolean => Encoding.UTF8.GetBytes(boolean ? "1" : "0"),
            _ => throw new InvalidDataException($"Invalid FT.AGGREGATE field '{alias}'.")
        };
    }

    private static object? ReadNumeric(IReadOnlyDictionary<string, object?> row, string alias, Type type)
    {
        var raw = RawField(row, alias);
        var underlying = Nullable.GetUnderlyingType(type);
        if (raw is null && underlying is not null)
            return null;
        if (raw is null)
            throw new InvalidDataException($"Missing FT.AGGREGATE numeric output '{alias}'.");
        var target = underlying ?? type;
        if (target == typeof(double) || target == typeof(float))
        {
            if (!double.TryParse(raw.Value.Span, NumberStyles.Float, CultureInfo.InvariantCulture, out var floating) ||
                !double.IsFinite(floating) || (target == typeof(float) && !float.IsFinite((float)floating)))
                throw new InvalidDataException($"Invalid FT.AGGREGATE numeric output '{alias}'.");
            return target == typeof(float) ? (object)(float)floating : floating;
        }
        if (!decimal.TryParse(raw.Value.Span, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ||
            target != typeof(decimal) && decimal.Truncate(number) != number)
            throw new InvalidDataException($"Invalid FT.AGGREGATE numeric output '{alias}'.");
        return Convert.ChangeType(number, target, CultureInfo.InvariantCulture);
    }

    private static bool Numeric(Type type) => Type.GetTypeCode(Nullable.GetUnderlyingType(type) ?? type) is
        >= TypeCode.SByte and <= TypeCode.Decimal && !(Nullable.GetUnderlyingType(type) ?? type).IsEnum;

    private static bool PreservesNumber(Type from, Type to)
    {
        from = Nullable.GetUnderlyingType(from) ?? from;
        to = Nullable.GetUnderlyingType(to) ?? to;
        return from == to || to == typeof(double) &&
            Type.GetTypeCode(from) is >= TypeCode.SByte and <= TypeCode.UInt32 or TypeCode.Single ||
            to == typeof(long) && Type.GetTypeCode(from) is >= TypeCode.SByte and <= TypeCode.UInt32 ||
            to == typeof(int) && Type.GetTypeCode(from) is >= TypeCode.SByte and <= TypeCode.UInt16;
    }

    private static string Number(object? value) => value switch
    {
        bool boolean => boolean ? "1" : "0",
        not null when Numeric(value.GetType()) => ValkeyGrammar.Number(Convert.ToDouble(value, CultureInfo.InvariantCulture)),
        _ => throw Unsupported("expected a finite numeric literal")
    };

    private static string? ReducerName(MethodCallExpression call) => call.Method.DeclaringType == typeof(CommonFunctions)
        ? call.Method.Name switch
        {
            "count" or "count_big" => "COUNT",
            "sum" => "SUM",
            "min" => "MIN",
            "max" => "MAX",
            "avg" => "AVG",
            _ => null
        } : null;

    private static Expression Body(Expression expression) => expression is LambdaExpression lambda ? lambda.Body : expression;
    private static string Count(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static NotSupportedException Unsupported(string reason) => new($"Valkey FT.AGGREGATE does not support {reason}.");

    private sealed class PipelineProbe(bool onlyReducers) : ExpressionVisitor
    {
        private bool _required;

        internal static bool Requires(Expression? expression) => Probe(expression, onlyReducers: false);
        internal static bool ContainsReducer(Expression? expression) => Probe(expression, onlyReducers: true);

        private static bool Probe(Expression? expression, bool onlyReducers)
        {
            var probe = new PipelineProbe(onlyReducers);
            probe.Visit(expression);
            return probe._required;
        }

        public override Expression? Visit(Expression? node)
        {
            if (_required || node is null || node.NodeType == ExpressionType.Extension)
                return node;
            _required = node is MethodCallExpression call && ReducerName(call) is not null ||
                !onlyReducers && Numeric(node.Type) && node.NodeType is (ExpressionType.Add or
                    ExpressionType.Subtract or ExpressionType.Multiply or ExpressionType.Divide or ExpressionType.Negate);
            return _required ? node : base.Visit(node);
        }
    }
}
