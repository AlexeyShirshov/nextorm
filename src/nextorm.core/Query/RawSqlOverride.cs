using System.Reflection;

namespace NextORM.Core;

/// <summary>
/// Carries a manually supplied SQL body and an optional parameter object for a query command,
/// overriding the generated SQL. It is an implementation detail of <c>WithSql</c>/<c>PrepareFromSql</c>.
/// </summary>
internal sealed class RawSqlOverride
{
    private readonly object? _parameters;
    private readonly PropertyInfo[] _properties;
    private readonly IReadOnlyList<Parameter>? _parameterList;

    internal RawSqlOverride(string sql, object? parameters)
    {
        ManualSql = sql;
        _parameters = parameters;
        _properties = parameters?.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public) ?? [];
        ParameterNames = Array.ConvertAll(_properties, static property => property.Name);
    }

    private RawSqlOverride(string sql, IReadOnlyList<Parameter> parameters)
    {
        ManualSql = sql;
        _parameters = null;
        _properties = [];
        _parameterList = parameters;
        var names = new string[parameters.Count];
        for (var i = 0; i < parameters.Count; i++)
            names[i] = parameters[i].Name;
        ParameterNames = names;
    }

    /// <summary>
    /// Creates an override carrying already-built parameter descriptors (engine-rendered
    /// mutation SQL, #559 B-02 corrective): names, values and descriptor metadata travel
    /// unchanged into the canonical plan, exactly as a planner-rendered statement's would.
    /// </summary>
    internal static RawSqlOverride FromParameters(string sql, IReadOnlyList<Parameter> parameters)
        => new(sql, parameters);

    internal string ManualSql { get; }

    // Only these ordered names travel into the plan key; neither reflection metadata nor the bag does.
    internal ReadOnlyMemory<string> ParameterNames { get; }

    internal List<Parameter> MakeParams()
    {
        if (_parameterList is not null)
            return new List<Parameter>(_parameterList);

        var parameters = new List<Parameter>(_properties.Length);
        foreach (var property in _properties)
        {
            parameters.Add(new Parameter(property.Name, property.GetValue(_parameters)));
        }
        return parameters;
    }

    internal object?[]? ReadValues()
    {
        if (_parameterList is not null)
        {
            if (_parameterList.Count == 0)
                return null;

            var listValues = new object?[_parameterList.Count];
            for (var i = 0; i < listValues.Length; i++)
                listValues[i] = _parameterList[i].Value ?? DBNull.Value;
            return listValues;
        }

        if (_properties.Length == 0)
        {
            return null;
        }

        var values = new object?[_properties.Length];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = _properties[i].GetValue(_parameters) ?? DBNull.Value;
        }
        return values;
    }
}
