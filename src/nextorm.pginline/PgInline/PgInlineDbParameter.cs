using System.Collections;
using System.Data;
using System.Data.Common;

namespace NextORM.Postgres;

/// <summary>
/// One ADO.NET parameter bound on a <see cref="PgInlineDbCommand"/>. The value is carried as the
/// planned CLR value and converted through <see cref="PgInlineSqlTranslator.ToPgParameter(object?)"/>
/// at execution time, so provider typing stays with the engine-side conversion.
/// </summary>
internal sealed class PgInlineDbParameter : DbParameter
{
    internal PgInlineDbParameter(string parameterName, object? value)
    {
        ParameterName = parameterName;
        Value = value;
    }

    /// <inheritdoc/>
    public override DbType DbType { get; set; }

    /// <inheritdoc/>
    public override ParameterDirection Direction { get; set; } = ParameterDirection.Input;

    /// <inheritdoc/>
    public override bool IsNullable { get; set; } = true;

    private string _parameterName = string.Empty;
    private string _sourceColumn = string.Empty;

    /// <inheritdoc/>
#pragma warning disable CS8765 // The framework annotates these setters as accepting null while the getters return non-null; assignments coalesce null to empty.
    public override string ParameterName
    {
        get => _parameterName;
        set => _parameterName = value ?? string.Empty;
    }
#pragma warning restore CS8765

    /// <inheritdoc/>
    public override int Size { get; set; }

    /// <inheritdoc/>
#pragma warning disable CS8765 // The framework annotates these setters as accepting null while the getters return non-null; assignments coalesce null to empty.
    public override string SourceColumn
    {
        get => _sourceColumn;
        set => _sourceColumn = value ?? string.Empty;
    }
#pragma warning restore CS8765

    /// <inheritdoc/>
    public override bool SourceColumnNullMapping { get; set; }

    /// <inheritdoc/>
    public override object? Value { get; set; }

    /// <inheritdoc/>
    public override void ResetDbType() => DbType = DbType.Object;
}

/// <summary>
/// Ordered parameter collection of a <see cref="PgInlineDbCommand"/>, in binding order. The planner
/// binds <c>@name</c> placeholders by name; execution translates them positionally through
/// <see cref="PgInlineSqlTranslator"/>.
/// </summary>
internal sealed class PgInlineDbParameterCollection : DbParameterCollection
{
    private readonly List<DbParameter> _parameters = [];

    /// <inheritdoc/>
    public override int Count => _parameters.Count;

    /// <inheritdoc/>
    public override object SyncRoot => ((ICollection)_parameters).SyncRoot;

    /// <inheritdoc/>
    public override int Add(object value)
    {
        var parameter = RequireParameter(value);
        _parameters.Add(parameter);
        return _parameters.Count - 1;
    }

    /// <inheritdoc/>
    public override void AddRange(Array values)
    {
        ArgumentNullException.ThrowIfNull(values);
        foreach (var value in values)
            Add(value!);
    }

    /// <inheritdoc/>
    public override void Clear() => _parameters.Clear();

    /// <inheritdoc/>
    public override bool Contains(object value)
        => value is DbParameter parameter && _parameters.Contains(parameter);

    /// <inheritdoc/>
    public override bool Contains(string parameterName)
        => IndexOf(parameterName) >= 0;

    /// <inheritdoc/>
    public override void CopyTo(Array array, int index)
        => ((ICollection)_parameters).CopyTo(array, index);

    /// <inheritdoc/>
    public override IEnumerator GetEnumerator() => _parameters.GetEnumerator();

    /// <inheritdoc/>
    public override int IndexOf(object value)
        => value is DbParameter parameter ? _parameters.IndexOf(parameter) : -1;

    /// <inheritdoc/>
    public override int IndexOf(string parameterName)
    {
        for (var i = 0; i < _parameters.Count; i++)
        {
            if (string.Equals(_parameters[i].ParameterName, parameterName, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    /// <inheritdoc/>
    public override void Insert(int index, object value)
        => _parameters.Insert(index, RequireParameter(value));

    /// <inheritdoc/>
    public override void Remove(object value)
    {
        if (value is DbParameter parameter)
            _parameters.Remove(parameter);
    }

    /// <inheritdoc/>
    public override void RemoveAt(int index) => _parameters.RemoveAt(index);

    /// <inheritdoc/>
    public override void RemoveAt(string parameterName)
    {
        var index = IndexOf(parameterName);
        if (index >= 0)
            _parameters.RemoveAt(index);
    }

    /// <inheritdoc/>
    protected override DbParameter GetParameter(int index) => _parameters[index];

    /// <inheritdoc/>
    protected override DbParameter GetParameter(string parameterName)
    {
        var index = IndexOf(parameterName);
        if (index < 0)
            throw new ArgumentException($"No parameter named '{parameterName}' is bound on this command.", nameof(parameterName));

        return _parameters[index];
    }

    /// <inheritdoc/>
    protected override void SetParameter(int index, DbParameter value)
    {
        ArgumentNullException.ThrowIfNull(value);
        _parameters[index] = value;
    }

    /// <inheritdoc/>
    protected override void SetParameter(string parameterName, DbParameter value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var index = IndexOf(parameterName);
        if (index < 0)
            _parameters.Add(value);
        else
            _parameters[index] = value;
    }

    private static DbParameter RequireParameter(object value)
        => value as DbParameter
           ?? throw new ArgumentException($"Only DbParameter instances can be bound on a PgInline command; got '{value?.GetType().FullName}'.", nameof(value));
}
