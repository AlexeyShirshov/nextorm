namespace NextORM.OData;

/// <summary>CSDL name validation shared by the builder and the resolver.</summary>
internal static class ODataIdentifiers
{
    /// <summary>
    /// The simple (namespace-free) CSDL name of a CLR type: the metadata name without any
    /// generic arity suffix. Throws when the result is not a valid CSDL identifier.
    /// </summary>
    public static string SimpleName(Type type)
    {
        var name = type.Name;
        var tick = name.IndexOf('`');
        if (tick >= 0)
            name = name[..tick];
        if (!IsIdentifier(name))
            throw new InvalidOperationException($"Type '{type.FullName}' has no usable OData name: '{name}' is not a valid CSDL identifier.");
        return name;
    }

    public static bool IsIdentifier(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return false;
        if (!char.IsLetter(value[0]) && value[0] != '_')
            return false;
        for (var i = 1; i < value.Length; i++)
        {
            if (!char.IsLetterOrDigit(value[i]) && value[i] != '_')
                return false;
        }

        return true;
    }

    public static void ThrowIfInvalidIdentifier(string value, string paramName)
    {
        if (!IsIdentifier(value))
            throw new ArgumentException($"'{value}' is not a valid OData identifier: identifiers start with a letter or underscore and contain only letters, digits and underscores.", paramName);
    }

    public static void ThrowIfInvalidNamespace(string namespaceName)
    {
        foreach (var segment in namespaceName.Split('.'))
        {
            if (!IsIdentifier(segment))
                throw new ArgumentException($"'{namespaceName}' is not a valid OData namespace: it must be a dotted sequence of identifiers, each starting with a letter or underscore and containing only letters, digits and underscores.", nameof(namespaceName));
        }
    }
}
