using NextORM.Core;

namespace NextORM.SqlServer;

/// <summary>Declares and uses managed SQL Server integer variables in one variant of an ordered batch.</summary>
public sealed class SqlServerVariantVariables
{
    private readonly VariantTemporaryBatch _batch;
    private readonly string _prefix = Guid.NewGuid().ToString("N");
    private readonly Dictionary<string, (string Physical, bool Table)> _names = new(StringComparer.Ordinal);
    private int _parameter;

    private SqlServerVariantVariables(VariantTemporaryBatch batch) => _batch = batch;

    /// <summary>Creates an isolated variable scope for the supplied SQL Server batch declaration.</summary>
    /// <param name="batch">The declaration for the current variant.</param>
    /// <returns>The variable scope.</returns>
    public static SqlServerVariantVariables For(VariantTemporaryBatch batch)
    {
        ArgumentNullException.ThrowIfNull(batch);
        if (batch.Context is not SqlServerDataContext)
            throw new NotSupportedException("Managed integer variables require a SQL Server data context.");
        return new SqlServerVariantVariables(batch);
    }

    /// <summary>Declares a scalar integer variable and initializes it from a bound value.</summary>
    /// <param name="name">The logical name.</param>
    /// <param name="value">The initial value.</param>
    public void DeclareInt(string name, int value)
        => AddValue($"DECLARE {Declare(name, false)} int = ", value);

    /// <summary>Declares a table variable with one non-null integer column.</summary>
    /// <param name="name">The logical name.</param>
    public void DeclareIntTable(string name)
        => Add($"DECLARE {Declare(name, true)} TABLE ([Value] int NOT NULL)");

    /// <summary>Inserts the current scalar value into the table variable.</summary>
    /// <param name="table">The logical table variable name.</param>
    /// <param name="scalar">The logical scalar variable name.</param>
    public void InsertInt(string table, string scalar)
        => Add($"INSERT INTO {Resolve(table, true)} ([Value]) VALUES ({Resolve(scalar, false)})");

    /// <summary>Assigns a bound value to the scalar variable.</summary>
    /// <param name="name">The logical scalar variable name.</param>
    /// <param name="value">The replacement value.</param>
    public void SetInt(string name, int value)
        => AddValue($"SET {Resolve(name, false)} = ", value);

    /// <summary>Replaces every value in the table variable with the current scalar value.</summary>
    /// <param name="table">The logical table variable name.</param>
    /// <param name="scalar">The logical scalar variable name.</param>
    public void UpdateIntTable(string table, string scalar)
        => Add($"UPDATE {Resolve(table, true)} SET [Value] = {Resolve(scalar, false)}");

    /// <summary>Adds a result set containing the scalar variable's value.</summary>
    /// <param name="name">The logical scalar variable name.</param>
    public void ReadInt(string name) => Read($"SELECT {Resolve(name, false)} AS [Value]");

    /// <summary>Adds a result set containing the values from the table variable.</summary>
    /// <param name="name">The logical table variable name.</param>
    public void ReadIntTable(string name) => Read($"SELECT [Value] FROM {Resolve(name, true)}");

    private string Declare(string logical, bool table)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logical);
        var physical = $"@__nv_{_prefix}_{_names.Count}";
        if (!_names.TryAdd(logical, (physical, table)))
            throw new ArgumentException("The logical variable name is already declared.", nameof(logical));
        return physical;
    }

    private string Resolve(string logical, bool table)
    {
        if (!_names.TryGetValue(logical, out var symbol) || symbol.Table != table)
            throw new ArgumentException("The requested logical variable has not been declared with that kind.", nameof(logical));
        return symbol.Physical;
    }

    private void Add(string sql) =>
        _batch.Steps.Add(BatchStepSpec.ForManagedSql(new BatchStatement(sql, Array.Empty<Parameter>())));

    private void AddValue(string prefix, int value)
    {
        var parameter = $"__nv_p_{_prefix}_{_parameter++}";
        _batch.Steps.Add(BatchStepSpec.ForManagedSql(new BatchStatement(
            prefix + "@" + parameter, [new Parameter(parameter, value)])));
    }

    private void Read(string sql) => _batch.AddQuery(_batch.Context.FromSql(sql)
        .CopyWithMappingVariant(_batch.Variant).Select(row => row.GetInt32("Value")));
}
