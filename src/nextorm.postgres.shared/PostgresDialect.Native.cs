using NextORM.Core;

namespace NextORM.Postgres;

// No new public dialect type or reference to the original provider assembly.
// Execution and optional extension flags remain off until implemented.
internal partial class PostgresDialect
{
    // Logical plan parameter names, not SQL ready for native execution.
    // The command recipe must lower these to positional $n bindings once.
    public override string MakeParam(string name) => $"@{name}";

    private static partial string? ProviderTypeName(Type type)
    {
        if (type.IsArray && type.GetElementType() is { } element &&
            (Nullable.GetUnderlyingType(element) ?? element) == typeof(Vector))
            return "vector[]";

        return (Nullable.GetUnderlyingType(type) ?? type) == typeof(Vector)
            ? "vector"
            : null;
    }
}
