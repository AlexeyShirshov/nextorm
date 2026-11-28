using System.Data.Common;

namespace NextORM.Core;

internal static class CommandParameterLimit
{
    internal static void Validate(ISqlDialect? dialect, DbConnection connection, int count)
    {
        if (count == 0 || dialect is not SqlDialectBase provider)
            return;

        var limit = provider.GetParameterLimit(connection);
        if (count > limit)
        {
            throw new InvalidOperationException(
                $"The SQL command has {count} parameters, exceeding the {provider.GetType().Name} limit of {limit}. "
                + "Use a table or table-valued parameter for large collections, or execute separate commands.");
        }
    }
}
