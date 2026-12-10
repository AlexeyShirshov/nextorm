using System.Data.Common;

namespace NextORM.LibSql;

// The ADO.NET parser calls Remove for an unquoted, omitted value. Do not turn an explicitly
// selected (but invalid) replica into direct SQL, including with an aliased or repeated key.
internal sealed class LibSqlConnectionSettings : DbConnectionStringBuilder
{
    public override bool Remove(string keyword)
    {
        if (keyword.Equals("Replica Path", StringComparison.OrdinalIgnoreCase)
            || keyword.Equals("ReplicaPath", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Replica Path must name a local file.", "connectionString");

        return base.Remove(keyword);
    }
}
