using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using NextORM.Core;

namespace NextORM.Core.Tests;

/// <summary>
/// Provider-free SQL context shared by the cached-path tests: it runs the real <see cref="QueryPlanner"/>
/// against a fake connection, so a miss/hit pair exercises the actual preparation and binding path
/// without a database.
/// </summary>
internal sealed class BinderTestContext : DataContext
{
    private readonly FakeConnection _connection = new();

    public BinderTestContext() : base(new DataContextBuilder())
    {
        // Several shape tests build a command straight from a QueryDefinition (CreateCapturedCommand)
        // without materialising the entity, so the planner's table-name lookup must not depend on
        // another test method having called From<ProbeEntity>() first: register the probe type here,
        // which makes the class order-independent.
        _ = this.From<ProbeEntity>();
    }

    public override ISqlDialect Dialect => BinderTestDialect.Instance;

    public override DbParameter CreateParam(string name, object? value) => new FakeParameter(name) { Value = value };

    protected override DbConnection CreateDbConnection(string? connectionString) => _connection;
}

internal sealed class ProbeEntity
{
    public int Id { get; set; }
    public string? Name { get; set; }
}

internal sealed class BinderTestDialect : SqlDialectBase
{
    internal static readonly BinderTestDialect Instance = new();

    public override string MakeParam(string name) => "@" + name;

    public override void MakePage(Paging paging, StringBuilder sqlBuilder, KeywordCase keywordCase = KeywordCase.Lower)
    {
    }
}

internal sealed class FakeParameter(string name) : DbParameter
{
    public override DbType DbType { get; set; }

    public override ParameterDirection Direction { get; set; }

    public override bool IsNullable { get; set; }

    [AllowNull]
    public override string ParameterName { get; set; } = name;

    public override int Size { get; set; }

    [AllowNull]
    public override string SourceColumn { get; set; } = string.Empty;

    public override bool SourceColumnNullMapping { get; set; }

    public override object? Value { get; set; }

    public override void ResetDbType()
    {
    }
}

internal sealed class FakeConnection : DbConnection
{
    [AllowNull]
    public override string ConnectionString { get; set; } = string.Empty;

    public override string Database => string.Empty;

    public override string DataSource => string.Empty;

    public override string ServerVersion => string.Empty;

    public override ConnectionState State => ConnectionState.Closed;

    public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();

    public override void Close()
    {
    }

    public override void Open()
    {
    }

    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => throw new NotSupportedException();

    protected override DbCommand CreateDbCommand() => new FakeCommand();
}

internal sealed class FakeCommand : DbCommand
{
    private readonly FakeParameterCollection _parameters = new();

    [AllowNull]
    protected override DbConnection DbConnection { get; set; } = null!;

    protected override DbParameterCollection DbParameterCollection => _parameters;

    [AllowNull]
    protected override DbTransaction DbTransaction { get; set; } = null!;

    [AllowNull]
    public override string CommandText { get; set; } = string.Empty;

    public override int CommandTimeout { get; set; }

    public override CommandType CommandType { get; set; }

    public override bool DesignTimeVisible { get; set; }

    public override UpdateRowSource UpdatedRowSource { get; set; }

    protected override DbParameter CreateDbParameter() => new FakeParameter(string.Empty);

    public override void Cancel()
    {
    }

    public override int ExecuteNonQuery() => throw new NotSupportedException();

    public override object ExecuteScalar() => throw new NotSupportedException();

    public override void Prepare()
    {
    }

    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => throw new NotSupportedException();
}

internal sealed class FakeParameterCollection : DbParameterCollection
{
    private readonly List<DbParameter> _items = [];

    public override int Count => _items.Count;

    public override object SyncRoot => this;

    public override int Add(object value)
    {
        _items.Add((DbParameter)value);
        return _items.Count - 1;
    }

    public override void AddRange(Array values)
    {
        foreach (var value in values)
            Add(value!);
    }

    public override void Clear() => _items.Clear();

    public override bool Contains(object value) => _items.Contains((DbParameter)value);

    public override bool Contains(string? value) => _items.Any(p => p.ParameterName == value);

    public override void CopyTo(Array array, int index) => ((ICollection)_items).CopyTo(array, index);

    public override IEnumerator GetEnumerator() => _items.GetEnumerator();

    public override int IndexOf(object value) => _items.IndexOf((DbParameter)value);

    public override int IndexOf(string? parameterName) => _items.FindIndex(p => p.ParameterName == parameterName);

    public override void Insert(int index, object value) => _items.Insert(index, (DbParameter)value);

    public override void Remove(object value) => _items.Remove((DbParameter)value);

    public override void RemoveAt(int index) => _items.RemoveAt(index);

    public override void RemoveAt(string? parameterName) => _items.RemoveAll(p => p.ParameterName == parameterName);

    protected override DbParameter GetParameter(int index) => _items[index];

    protected override DbParameter GetParameter(string? parameterName) => _items[IndexOf(parameterName)];

    protected override void SetParameter(int index, DbParameter value) => _items[index] = value;

    protected override void SetParameter(string? parameterName, DbParameter value)
    {
        var index = IndexOf(parameterName);
        if (index < 0)
            Add(value);
        else
            _items[index] = value;
    }
}
