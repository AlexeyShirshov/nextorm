using System.Data;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;

namespace NextORM.Core;

public sealed partial class BatchBuilder
{
    private readonly HashSet<string> _tableVariableNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _tableVariableOwner = new();

    /// <summary>Declares an empty, typed SQL Server table variable in this batch.</summary>
    public BatchTableVariable<T> DeclareTableVariable<T>(string variableName)
        => DeclareTableVariable<T>(variableName, static _ => { });

    /// <summary>Declares a SQL Server table variable with local column overrides.</summary>
    public BatchTableVariable<T> DeclareTableVariable<T>(string variableName, Action<BatchTableVariableSchema<T>> configure)
    {
        RequireMutationSlot(_context, nameof(variableName));
        var context = RequireSqlServerBatchContext("Batch table variables require SQL Server.");

        ArgumentNullException.ThrowIfNull(configure);
        var name = NormalizeCaptureVariableName(variableName, nameof(variableName));
        if (name.Length > 128)
            throw new ArgumentException("A batch table variable name cannot exceed 128 characters.", nameof(variableName));

        var (shape, definitions) = BuildTypedBatchTable<T>(context, name, configure);
        RequireMutationSlot(_context, nameof(variableName));
        if (_captures.Keys.Any(key => StringComparer.OrdinalIgnoreCase.Equals(key, name)) || !_tableVariableNames.Add(name))
            throw new InvalidOperationException($"The batch table variable '{name}' is already registered.");
        _steps.Add(BatchStepSpec.ForTableVariable($"declare {name} table ({definitions})", [], declaration: name));
        return new BatchTableVariable<T>(_tableVariableOwner, name, shape);
    }

    /// <summary>Creates an empty, typed SQL Server local temporary table for this batch.</summary>
    public BatchTemporaryTable<T> CreateTempTable<T>(string tableName)
        => CreateTempTable<T>(tableName, static _ => { });

    /// <summary>Creates a SQL Server local temporary table with local column overrides.</summary>
    public BatchTemporaryTable<T> CreateTempTable<T>(string tableName, Action<BatchTableVariableSchema<T>> configure)
    {
        RequireMutationSlot(_context, nameof(tableName));
        var context = RequireSqlServerBatchContext("Typed batch temporary tables require SQL Server.");
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        ArgumentNullException.ThrowIfNull(configure);
        if (tableName.Length is < 2 or > 116 || tableName[0] != '#' || !BatchReadExpression.IsPlainIdentifier(tableName.AsSpan(1)))
            throw new ArgumentException("Use a local SQL Server temporary table name such as '#r'.", nameof(tableName));

        var (shape, definitions) = BuildTypedBatchTable<T>(context, tableName, configure);
        RequireMutationSlot(_context, nameof(tableName));
        if (!_tableVariableNames.Add(tableName))
            throw new InvalidOperationException($"The batch temporary table '{tableName}' is already registered.");

        // The bound name makes SqlClient execute even an otherwise parameterless batch in
        // a nested SQL scope. SQL Server drops local tables created there on scope exit.
        // Reject an outer table of the same name rather than shadowing it.
        var parameterName = TableVariableParameterName(0);
        var dialect = context.Dialect;
        var sql = $"if object_id({dialect.MakeParam(parameterName)}, 'U') is not null "
            + "throw 50000, 'A local temporary table with this name already exists.', 1; "
            + $"create table {dialect.QuoteIdentifier(tableName)} ({definitions})";
        _steps.Add(BatchStepSpec.ForTableVariable(sql, [new Parameter(parameterName, "tempdb.." + tableName)]));
        return new BatchTemporaryTable<T>(new BatchTableVariable<T>(_tableVariableOwner, tableName, shape));
    }

    private DataContext RequireSqlServerBatchContext(string message)
        => _context is DataContext { Dialect: { SupportsOutputInto: true, SupportsStoredProcedures: true, BatchUsesJoinedCommand: true } } context
            ? context : throw new NotSupportedException(message);

    private (QueryCommand<T> Shape, string Definitions) BuildTypedBatchTable<T>(
        DataContext context, string name, Action<BatchTableVariableSchema<T>> configure)
    {
        var dialect = context.Dialect;
        var schema = new BatchTableVariableSchema<T>();
        configure(schema);
        var metadata = context.EntityMetadataProvider.GetMetadata(typeof(T), MappingVariant.Default);
        var properties = metadata.Properties;
        if (properties.Count is 0 or > 1024)
            throw new ArgumentException("A batch table variable requires between 1 and 1024 mapped columns.", nameof(configure));

        var columns = new SelectExpression[properties.Count];
        var definitions = new string[properties.Count];
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var nullability = new NullabilityInfoContext();
        for (var i = 0; i < columns.Length; i++)
        {
            var property = properties[i];
            var member = property.PropertyInfo;
            var local = schema.Find(member);
            var column = local?.Name ?? SqlMutationBuilder.ResolveColumnName(property, context.NamingConvention);
            if (string.IsNullOrWhiteSpace(column) || column.Length > 128 || column.Any(char.IsControl) || !names.Add(column))
                throw new ArgumentException($"Invalid or duplicate batch table variable column '{column}'.", nameof(configure));

            var provider = property.Converter?.ProviderType ?? member.PropertyType;
            var nullable = local?.Nullable ?? (Nullable.GetUnderlyingType(provider) is not null
                || (!provider.IsValueType && nullability.Create(member).ReadState != NullabilityState.NotNull));
            var typeName = RenderTableVariableType(provider, property, local);
            definitions[i] = dialect.QuoteIdentifier(column) + " " + typeName + (nullable ? " null" : " not null");
            columns[i] = new SelectExpression(member.PropertyType)
            {
                Index = i, PropertyInfo = member, PropertyName = member.Name, OutputName = column,
                IsProjectionOutputReference = true,
                PhysicalColumnName = column, ProviderType = property.Converter?.ProviderType, Converter = property.Converter,
                DurationUnit = property.DurationUnit, DurationPrecision = property.DurationPrecision,
            };
        }

        foreach (var member in schema.Members)
            if (!properties.Any(p => MemberInfoExtensions.SameProperty(p.PropertyInfo, member)))
                throw new ArgumentException($"'{member.Name}' is not a mapped batch table variable column.", nameof(configure));

        var shape = _context.CreateCommand<T>(new QueryDefinition { SrcType = typeof(T) });
        shape.From = new FromExpression(name) { IsTableVariableSource = name[0] == '@', BatchTableVariableOwner = _tableVariableOwner };
        shape.SetSelectList(columns);
        return (shape, string.Join(", ", definitions));
    }

    /// <summary>Starts a typed query over a table variable declared in this batch.</summary>
    public EntityBuilder<T> From<T>(BatchTableVariable<T> variable)
    {
        ArgumentNullException.ThrowIfNull(variable);
        RequireTableVariableOwner(variable.Owner);
        return new EntityBuilder<T>(_context)
        {
            Logger = _context.CommandLogger,
            QuoteIdentifiers = true,
            SourceFrom = new FromExpression(variable.Name, variable.Shape)
            {
                IsTableVariableSource = variable.Name[0] == '@',
                BatchTableVariableOwner = variable.Owner,
            },
        };
    }

    /// <summary>Starts a typed query over a temporary table created by this batch.</summary>
    public EntityBuilder<T> From<T>(BatchTemporaryTable<T> table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return From(table.Target);
    }

    /// <summary>Selects the temporary table columns in the order supplied by an insert source.</summary>
    public BatchTableVariableInsert<T> InsertInto<T, TColumns>(BatchTemporaryTable<T> table, Expression<Func<T, TColumns>> columns)
    {
        ArgumentNullException.ThrowIfNull(table);
        return InsertInto(table.Target, columns);
    }

    /// <summary>Selects the destination columns in the order supplied by an insert source.</summary>
    public BatchTableVariableInsert<T> InsertInto<T, TColumns>(BatchTableVariable<T> variable, Expression<Func<T, TColumns>> columns)
    {
        ArgumentNullException.ThrowIfNull(variable);
        ArgumentNullException.ThrowIfNull(columns);
        RequireTableVariableOwner(variable.Owner);
        RequireMutationSlot(_context, nameof(variable));
        var expressions = columns.Body is NewExpression tuple ? tuple.Arguments.AsEnumerable() : [columns.Body];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var target = new List<SelectExpression>();
        foreach (var expression in expressions)
        {
            var member = BatchTableVariableSchema<T>.GetMember(columns.Parameters[0], expression);
            var column = variable.Shape.SelectList!.FirstOrDefault(c => MemberInfoExtensions.SameProperty(c.PropertyInfo!, member));
            if (column is null || !seen.Add(column.PropertyName!))
                throw new ArgumentException("Insert needs distinct mapped batch table variable columns.", nameof(columns));
            target.Add(column);
        }
        if (target.Count == 0)
            throw new ArgumentException("Insert needs at least one batch table variable column.", nameof(columns));
        return new BatchTableVariableInsert<T>(this, variable, target.ToArray());
    }

    private void RequireTableVariableOwner(object owner)
    {
        if (!ReferenceEquals(owner, _tableVariableOwner))
            throw new InvalidOperationException("The batch table variable belongs to a different batch.");
    }

    internal void AddTableVariableStatement(string sql, IReadOnlyList<Parameter> parameters)
    {
        RequireMutationSlot(_context, nameof(sql));
        _steps.Add(BatchStepSpec.ForTableVariable(sql, parameters));
    }

    internal BatchBuilder AddTableVariableQuery(string sql, IReadOnlyList<Parameter> parameters, QueryCommand query, bool predicate)
    {
        ArgumentNullException.ThrowIfNull(query);
        RequireMutationSlot(_context, nameof(query));
        RequireSameContext(query);
        RequireCapturedSources(query);
        _steps.Add(BatchStepSpec.ForTableVariable(sql, parameters, query, predicate));
        return this;
    }

    /// <summary>Deletes the rows matching a predicate in this batch's table variable.</summary>
    public BatchBuilder Delete<T>(BatchTableVariable<T> variable, Expression<Func<T, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        var source = From(variable);
        return AddTableVariableQuery($"delete from {variable.Name}", [], source.Where(predicate).Select(x => x), predicate: true);
    }

    /// <summary>Updates one column of the rows matching a predicate in this batch's table variable.</summary>
    public BatchBuilder Update<T, TValue>(BatchTableVariable<T> variable, Expression<Func<T, TValue>> column,
        TValue value, Expression<Func<T, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(predicate);
        var source = From(variable);
        var target = ResolveTableVariableColumn(variable, column.Parameters[0], column.Body);
        var dialect = TableVariableDialect;
        var name = TableVariableParameterName(0);
        return AddTableVariableQuery($"update {variable.Name} set {dialect.QuoteIdentifier(target.OutputName!)} = {dialect.MakeParam(name)}",
            [new Parameter(name, ConvertTableVariableValue(target, value))], source.Where(predicate).Select(x => x), predicate: true);
    }

    private static SelectExpression ResolveTableVariableColumn<T>(BatchTableVariable<T> variable, ParameterExpression parameter, Expression expression)
    {
        var member = BatchTableVariableSchema<T>.GetMember(parameter, expression);
        return variable.Shape.SelectList!.FirstOrDefault(c => MemberInfoExtensions.SameProperty(c.PropertyInfo!, member))
            ?? throw new ArgumentException("Select a mapped batch table variable column.");
    }

    internal static object? ConvertTableVariableValue(SelectExpression column, object? value)
    {
        if (column.Converter is { } converter && (value is not null || converter.ConvertsNulls))
            value = converter.ConvertToProvider(value);
        return value is TimeSpan duration ? duration.Ticks : value;
    }

    internal ISqlDialect TableVariableDialect => ((DataContext)_context).Dialect;

    internal string TableVariableParameterName(int ordinal)
    {
        var name = $"b{_steps.Count.ToString(CultureInfo.InvariantCulture)}_tv{ordinal.ToString(CultureInfo.InvariantCulture)}";
        while (_tableVariableNames.Contains("@" + name) || _captures.Keys.Any(key => key.Equals("@" + name, StringComparison.OrdinalIgnoreCase)))
            name += "_";
        return name;
    }

    private static string RenderTableVariableType(Type providerType, IPropertyMetadata property, BatchTableVariableColumn? local)
    {
        var type = Nullable.GetUnderlyingType(providerType) ?? providerType;
        if (type.IsEnum)
            type = Enum.GetUnderlyingType(type);
        if (local?.Precision is not null && type != typeof(decimal))
            throw new ArgumentException("Decimal precision applies only to decimal batch table variable columns.");
        if (local?.MaxLength is int length && ((type != typeof(string) && type != typeof(byte[]))
            || length < 1 || length > (type == typeof(string) ? 4000 : 8000)))
            throw new ArgumentException("Invalid length for the batch table variable column's bound type.");
        if (type == typeof(decimal))
        {
            var precision = local?.Precision ?? property.DecimalPrecision ?? 38;
            var scale = local?.Scale ?? property.DecimalScale ?? 18;
            if (precision is < 1 or > 38 || scale < 0 || scale > precision)
                throw new ArgumentException("Invalid decimal precision or scale for a batch table variable column.");
            return FormattableString.Invariant($"decimal({precision},{scale})");
        }
        var size = local?.MaxLength?.ToString(CultureInfo.InvariantCulture) ?? "max";
        return Type.GetTypeCode(type) switch
        {
            TypeCode.Boolean => "bit",
            TypeCode.Byte => "tinyint",
            TypeCode.SByte or TypeCode.Int16 => "smallint",
            TypeCode.UInt16 or TypeCode.Int32 => "int",
            TypeCode.UInt32 or TypeCode.Int64 => "bigint",
            TypeCode.UInt64 => "decimal(20,0)",
            TypeCode.Single => "real",
            TypeCode.Double => "float",
            TypeCode.Char => "nchar(1)",
            TypeCode.String => $"nvarchar({size})",
            TypeCode.DateTime => "datetime2",
            _ when type == typeof(byte[]) => $"varbinary({size})",
            _ when type == typeof(Guid) => "uniqueidentifier",
            _ when type == typeof(DateTimeOffset) => "datetimeoffset",
            _ when type == typeof(DateOnly) => "date",
            _ when type == typeof(TimeOnly) => "time",
            _ when type == typeof(TimeSpan) => "bigint",
            _ => throw new NotSupportedException($"Unsupported batch table variable column bound type '{type.Name}'."),
        };
    }
}

/// <summary>A typed local SQL Server temporary table usable only by the batch that creates it.</summary>
public sealed class BatchTemporaryTable<T>
{
    internal BatchTemporaryTable(BatchTableVariable<T> target) => Target = target;

    internal BatchTableVariable<T> Target { get; }
}

/// <summary>A typed SQL Server table variable usable only by the batch that declared it.</summary>
public sealed class BatchTableVariable<T>
{
    internal BatchTableVariable(object owner, string name, QueryCommand shape)
        => (Owner, Name, Shape) = (owner, name, shape);

    internal object Owner { get; }
    internal string Name { get; }
    internal QueryCommand Shape { get; }
}

/// <summary>Configures local overrides of mapped columns in a SQL Server batch table.</summary>
public sealed class BatchTableVariableSchema<T>
{
    private readonly Dictionary<PropertyInfo, BatchTableVariableColumn> _columns = new();

    internal BatchTableVariableSchema() { }

    /// <summary>Configures the column of a directly selected mapped property.</summary>
    public BatchTableVariableColumn Property<TValue>(Expression<Func<T, TValue>> property)
    {
        ArgumentNullException.ThrowIfNull(property);
        var member = GetMember(property.Parameters[0], property.Body);
        if (!_columns.TryGetValue(member, out var column))
            _columns.Add(member, column = new BatchTableVariableColumn());
        return column;
    }

    internal IEnumerable<PropertyInfo> Members => _columns.Keys;

    internal BatchTableVariableColumn? Find(PropertyInfo member)
        => _columns.FirstOrDefault(pair => MemberInfoExtensions.SameProperty(pair.Key, member)).Value;

    internal static PropertyInfo GetMember(ParameterExpression row, Expression expression)
        => TypeFacts.UnwrapConvert(expression) is MemberExpression { Expression: var owner, Member: PropertyInfo member }
            && ReferenceEquals(owner, row)
            ? member
            : throw new ArgumentException("Select a direct property of the batch table variable row.");
}

/// <summary>Overrides the declaration of one column without changing the entity mapping.</summary>
public sealed class BatchTableVariableColumn
{
    internal BatchTableVariableColumn() { }
    internal string? Name { get; private set; }
    internal bool? Nullable { get; private set; }
    internal int? MaxLength { get; private set; }
    internal int? Precision { get; private set; }
    internal int? Scale { get; private set; }

    /// <summary>Sets the local SQL column name.</summary>
    public BatchTableVariableColumn HasName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        return this;
    }

    /// <summary>Sets whether SQL NULL is permitted in this declaration.</summary>
    public BatchTableVariableColumn IsNullable(bool nullable)
    {
        Nullable = nullable;
        return this;
    }

    /// <summary>Sets the length of a string or binary column.</summary>
    public BatchTableVariableColumn HasLength(int length)
    {
        MaxLength = length;
        return this;
    }

    /// <summary>Sets the precision and scale of a decimal column.</summary>
    public BatchTableVariableColumn DecimalPrecision(int precision, int scale)
    {
        Precision = precision;
        Scale = scale;
        return this;
    }
}

/// <summary>Supplies rows to a typed SQL Server batch table in the selected column order.</summary>
public sealed class BatchTableVariableInsert<T>
{
    private readonly BatchBuilder _batch;
    private readonly SelectExpression[] _columns;
    private readonly string _insert;

    internal BatchTableVariableInsert(BatchBuilder batch, BatchTableVariable<T> variable, SelectExpression[] columns)
    {
        _batch = batch;
        _columns = columns;
        var dialect = batch.TableVariableDialect;
        var name = variable.Name[0] == '@' ? variable.Name : dialect.QuoteIdentifier(variable.Name);
        _insert = $"insert into {name} ({string.Join(", ", columns.Select(c => dialect.QuoteIdentifier(c.OutputName!)))})";
    }

    /// <summary>Inserts the compatible result set of a stored procedure by column position.</summary>
    public BatchBuilder FromProcedure(string procedureName, params ProcedureParameter[] arguments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(procedureName);
        ArgumentNullException.ThrowIfNull(arguments);
        var parts = procedureName.Split('.');
        if (parts.Length > 4 || parts.Any(part => part.Length > 128 || !BatchReadExpression.IsPlainIdentifier(part)))
            throw new ArgumentException("A procedure name must be a qualified identifier, not SQL.", nameof(procedureName));
        var dialect = _batch.TableVariableDialect;
        var sql = _insert + " exec " + string.Join(".", parts.Select(dialect.QuoteIdentifier));
        var parameters = new Parameter[arguments.Length];
        var assignments = new string[arguments.Length];
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < parameters.Length; i++)
        {
            var argument = arguments[i];
            var name = argument.Name?.TrimStart('@');
            if (name is null || name.Length > 127 || !BatchReadExpression.IsPlainIdentifier(name)
                || argument.Name!.Length - name.Length > 1 || !names.Add(name))
                throw new ArgumentException("Procedure arguments require distinct, valid names.", nameof(arguments));
            if (argument.Direction != ParameterDirection.Input || argument.TypeName is not null
                || argument.Value is TableParameterValue or DataTable or IDataReader)
                throw new ArgumentException("Only scalar input procedure arguments are supported.", nameof(arguments));
            var placeholder = _batch.TableVariableParameterName(i);
            parameters[i] = new Parameter(placeholder, argument.Value) { DbType = argument.DbType, Size = argument.Size, IsBatchProcedureInput = true };
            assignments[i] = "@" + name + " = " + dialect.MakeParam(placeholder);
        }
        _batch.AddTableVariableStatement(parameters.Length == 0 ? sql : sql + " " + string.Join(", ", assignments), parameters);
        return _batch;
    }

    /// <summary>Inserts one row using the selected mapped properties of <paramref name="row"/>.</summary>
    public BatchBuilder FromValues(T row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var dialect = _batch.TableVariableDialect;
        var parameters = new Parameter[_columns.Length];
        var values = new string[_columns.Length];
        for (var i = 0; i < _columns.Length; i++)
        {
            var column = _columns[i];
            var name = _batch.TableVariableParameterName(i);
            var value = column.PropertyInfo!.GetValue(row);
            parameters[i] = new Parameter(name, BatchBuilder.ConvertTableVariableValue(column, value));
            values[i] = dialect.MakeParam(name);
        }
        _batch.AddTableVariableStatement(_insert + " values (" + string.Join(", ", values) + ")", parameters);
        return _batch;
    }

    /// <summary>Inserts the projected source rows by column position.</summary>
    public BatchBuilder FromSelect<TResult>(QueryCommand<TResult> source)
        => _batch.AddTableVariableQuery(_insert, [], source, predicate: false);
}
