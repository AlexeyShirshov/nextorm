using System.Text;

namespace NextORM.LINQPad;

/// <summary>
/// Generates the C# source of the dynamic typed context: one mapped entity interface per table
/// and a context class exposing <c>Db</c> plus one <c>EntityBuilder&lt;T&gt;</c> property per
/// table. The source is compiled in the LINQPad driver process via
/// <c>DataContextDriver.CompileSource</c>.
/// </summary>
internal static class DynamicContextSourceGenerator
{
    internal const string DefaultNamespace = "NextormDynamic";
    internal const string ContextTypeName = "NextormDynamicContext";

    /// <summary>Generates the full source file for the given tables (SQLite factory).</summary>
    /// <param name="tables">The tables to map.</param>
    /// <param name="nameSpace">The namespace to declare.</param>
    internal static string Generate(IReadOnlyList<SqliteTableModel> tables, string nameSpace)
        => Generate(tables, nameSpace, postgres: false);

    /// <summary>Generates the full source file for the given tables.</summary>
    /// <param name="tables">The tables to map.</param>
    /// <param name="nameSpace">The namespace to declare.</param>
    /// <param name="postgres">Whether the generated context opens PostgreSQL (true) or SQLite (false).</param>
    internal static string Generate(IReadOnlyList<SqliteTableModel> tables, string nameSpace, bool postgres)
        => Generate(tables, nameSpace, postgres ? NextormConnectionConfig.PostgresProvider : NextormConnectionConfig.SqliteProvider);

    /// <summary>
    /// Generates the full source file for the given tables and provider. The generated
    /// context opens its database through the provider's shared context factory
    /// (<c>NextormSqliteContextFactory</c>, <c>NextormPostgresContextFactory</c>,
    /// <c>NextormSqlServerContextFactory</c>, <c>NextormMySqlContextFactory</c>,
    /// <c>NextormMariaDbContextFactory</c> or <c>NextormClickHouseContextFactory</c>), so
    /// dynamic and static modes open the configured database the same way.
    /// </summary>
    /// <param name="tables">The tables to map.</param>
    /// <param name="nameSpace">The namespace to declare.</param>
    /// <param name="provider">The provider short name (see <see cref="FactoryNameFor"/>).</param>
    internal static string Generate(IReadOnlyList<SqliteTableModel> tables, string nameSpace, string provider)
    {
        var factoryName = FactoryNameFor(provider);
        var sb = new StringBuilder();
        sb.AppendLine("#nullable enable");
        sb.AppendLine("using System;");
        sb.AppendLine("using System.ComponentModel.DataAnnotations;");
        sb.AppendLine("using System.ComponentModel.DataAnnotations.Schema;");
        sb.AppendLine("using NextORM.Core;");
        sb.AppendLine("using NextORM.LINQPad;");
        sb.AppendLine();
        sb.AppendLine($"namespace {nameSpace};");
        sb.AppendLine();

        var entityNames = UniqueNames(tables.Select(t => EntityInterfaceName(t.Name)));
        var contextPropertyNames = UniqueNames(
            tables.Select(t => ContextPropertyName(t.Name)),
            reserved: ["Db"]);

        for (var ti = 0; ti < tables.Count; ti++)
        {
            var table = tables[ti];
            sb.AppendLine($"[SqlTable(\"{Escape(table.Name)}\")]");
            sb.AppendLine($"public interface {entityNames[ti]}");
            sb.AppendLine("{");
            var columnPropertyNames = UniqueNames(table.Columns.Select(c => PropertyName(c.Name)));
            for (var ci = 0; ci < table.Columns.Count; ci++)
            {
                var column = table.Columns[ci];
                if (column.PrimaryKeyOrdinal > 0)
                    sb.AppendLine("    [Key]");
                sb.AppendLine($"    [Column(\"{Escape(column.Name)}\")]");
                sb.AppendLine($"    {ClrType(column)} {columnPropertyNames[ci]} {{ get; set; }}");
            }

            sb.AppendLine("}");
            sb.AppendLine();
        }

        // Not sealed: LINQPad derives its generated UserQuery type from the context type.
        sb.AppendLine("public class NextormDynamicContext : IDisposable");
        sb.AppendLine("{");
        sb.AppendLine("    private readonly IDataContext _db;");
        sb.AppendLine();
        sb.AppendLine("    public NextormDynamicContext(string connectionString)");
        sb.AppendLine("    {");
        sb.AppendLine($"        _db = {factoryName}.Create(connectionString);");
        sb.AppendLine("    }");
        sb.AppendLine();
        sb.AppendLine("    public IDataContext Db => _db;");
        for (var ti = 0; ti < tables.Count; ti++)
        {
            sb.AppendLine();
            sb.AppendLine($"    public EntityBuilder<{entityNames[ti]}> {contextPropertyNames[ti]} => _db.From<{entityNames[ti]}>();");
        }

        sb.AppendLine();
        sb.AppendLine("    public void Dispose() => _db.Dispose();");
        sb.AppendLine("}");
        return sb.ToString();
    }

    /// <summary>The shared context-factory class the generated context uses for a provider.</summary>
    /// <param name="provider">The provider short name.</param>
    /// <returns>The factory class name in the <c>NextORM.LINQPad</c> namespace.</returns>
    /// <exception cref="ArgumentException">The provider is not one of the six supported providers.</exception>
    internal static string FactoryNameFor(string provider) => provider switch
    {
        NextormConnectionConfig.SqliteProvider => "NextormSqliteContextFactory",
        NextormConnectionConfig.PostgresProvider => "NextormPostgresContextFactory",
        NextormConnectionConfig.SqlServerProvider => "NextormSqlServerContextFactory",
        NextormConnectionConfig.MySqlProvider => "NextormMySqlContextFactory",
        NextormConnectionConfig.MariaDbProvider => "NextormMariaDbContextFactory",
        NextormConnectionConfig.ClickHouseProvider => "NextormClickHouseContextFactory",
        _ => throw new ArgumentException(
            $"Nextorm LINQPad driver: provider '{provider}' is not supported; only {NextormConnectionConfig.SupportedProvidersText} are supported.",
            nameof(provider)),
    };

    /// <summary>The entity interface name for a table (<c>customers</c> becomes <c>ICustomer</c>).</summary>
    internal static string EntityInterfaceName(string tableName) => "I" + Singularize(PascalCase(tableName));

    /// <summary>The context property name for a table (<c>customers</c> becomes <c>Customers</c>).</summary>
    internal static string ContextPropertyName(string tableName) => PascalCase(tableName);

    /// <summary>The CLR property name for a column (<c>author_id</c> becomes <c>AuthorId</c>).</summary>
    internal static string PropertyName(string columnName) => PascalCase(columnName);

    private static string ClrType(SqliteColumnModel column)
    {
        var declared = column.DeclaredType.ToUpperInvariant().Trim();
        var nullable = !column.NotNull && column.PrimaryKeyOrdinal == 0;
        string baseType;
        if (string.Equals(declared, "BIT", StringComparison.Ordinal)
            || declared.StartsWith("BIT(", StringComparison.Ordinal)
            || string.Equals(declared, "TINYINT(1)", StringComparison.Ordinal))
            baseType = "bool";
        else if (declared.Contains("UINT64", StringComparison.Ordinal))
            // ClickHouse UInt64 must stay ulong: the driver materializes UInt64 values,
            // and a long property fails the cast (checked before the INT rule below,
            // which "UINT64" would otherwise match).
            baseType = "ulong";
        else if (declared.Contains("UINT32", StringComparison.Ordinal))
            baseType = "uint";
        else if (declared.Contains("UINT16", StringComparison.Ordinal))
            baseType = "ushort";
        else if (declared.Contains("UINT8", StringComparison.Ordinal))
            baseType = "byte";
        else if (declared.Contains("INT", StringComparison.Ordinal))
            baseType = "long";
        else if (declared.Contains("BOOL", StringComparison.Ordinal))
            baseType = "bool";
        else if (declared.Contains("REAL", StringComparison.Ordinal)
            || declared.Contains("FLOA", StringComparison.Ordinal)
            || declared.Contains("DOUB", StringComparison.Ordinal))
            baseType = "double";
        else if (declared.Contains("DEC", StringComparison.Ordinal)
            || declared.Contains("NUMERIC", StringComparison.Ordinal)
            || declared.Contains("MONEY", StringComparison.Ordinal))
            baseType = "decimal";
        else if (declared.Contains("DATETIME", StringComparison.Ordinal)
            || declared.Contains("TIMESTAMP", StringComparison.Ordinal)
            || declared.StartsWith("DATE", StringComparison.Ordinal)
            || string.Equals(declared, "TIME", StringComparison.Ordinal)
            || declared.Contains("TIME WITHOUT TIME ZONE", StringComparison.Ordinal)
            || declared.Contains("TIME WITH TIME ZONE", StringComparison.Ordinal))
            baseType = "DateTime";
        else if (declared.Contains("UUID", StringComparison.Ordinal)
            || string.Equals(declared, "UNIQUEIDENTIFIER", StringComparison.Ordinal))
            baseType = "Guid";
        else if (declared.Contains("BLOB", StringComparison.Ordinal)
            || declared.Contains("BYTEA", StringComparison.Ordinal)
            || declared.Contains("BINARY", StringComparison.Ordinal)
            || declared.Contains("VARBINARY", StringComparison.Ordinal))
            baseType = "byte[]";
        else
            baseType = "string";

        return nullable ? $"{baseType}?" : baseType;
    }

    private static string Singularize(string pascalName)
    {
        if (pascalName.EndsWith("ies", StringComparison.OrdinalIgnoreCase) && pascalName.Length > 3)
            return pascalName[..^3] + "y";
        if (pascalName.EndsWith("ses", StringComparison.OrdinalIgnoreCase) && pascalName.Length > 3)
            return pascalName[..^2];
        if (pascalName.EndsWith('s') && !pascalName.EndsWith("ss", StringComparison.OrdinalIgnoreCase) && pascalName.Length > 1)
            return pascalName[..^1];
        return pascalName;
    }

    private static string PascalCase(string identifier)
    {
        var sb = new StringBuilder(identifier.Length);
        var capitalizeNext = true;
        foreach (var ch in identifier)
        {
            if (!char.IsLetterOrDigit(ch))
            {
                capitalizeNext = true;
                continue;
            }

            sb.Append(capitalizeNext ? char.ToUpperInvariant(ch) : ch);
            capitalizeNext = false;
        }

        var result = sb.ToString();
        if (result.Length == 0)
            return "Column";
        if (char.IsDigit(result[0]))
            result = "Col" + result;
        if (IsCSharpKeyword(result))
            result = "@" + result;
        return result;
    }

    private static bool IsCSharpKeyword(string word) => word switch
    {
        "abstract" or "as" or "base" or "bool" or "break" or "byte" or "case" or "catch" or "char" or "checked"
            or "class" or "const" or "continue" or "decimal" or "default" or "delegate" or "do" or "double" or "else"
            or "enum" or "event" or "explicit" or "extern" or "false" or "finally" or "fixed" or "float" or "for"
            or "foreach" or "goto" or "if" or "implicit" or "in" or "int" or "interface" or "internal" or "is" or "lock"
            or "long" or "namespace" or "new" or "null" or "object" or "operator" or "out" or "override" or "params"
            or "private" or "protected" or "public" or "readonly" or "ref" or "return" or "sbyte" or "sealed" or "short"
            or "sizeof" or "stackalloc" or "static" or "string" or "struct" or "switch" or "this" or "throw" or "true"
            or "try" or "typeof" or "uint" or "ulong" or "unchecked" or "unsafe" or "ushort" or "using" or "virtual"
            or "void" or "volatile" or "while" => true,
        _ => false,
    };

    /// <summary>
    /// Makes names unique within their scope by appending a deterministic numeric suffix
    /// (<c>2</c>, <c>3</c>, …) to later collisions; names listed in
    /// <paramref name="reserved"/> are treated as already taken. Non-colliding names are
    /// returned unchanged.
    /// </summary>
    private static List<string> UniqueNames(IEnumerable<string> names, IEnumerable<string>? reserved = null)
    {
        var used = reserved is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : new HashSet<string>(reserved, StringComparer.Ordinal);
        var result = new List<string>();
        foreach (var name in names)
        {
            var candidate = name;
            var suffix = 2;
            while (!used.Add(candidate))
                candidate = name + suffix++;
            result.Add(candidate);
        }

        return result;
    }

    // Formats a value as the contents of a regular C# string literal: escapes the
    // quote-neutral characters and every C# line terminator (CR, LF, NEL U+0085,
    // LS U+2028, PS U+2029) plus other control characters, so a table or column
    // name containing them cannot break out of the generated literal.
    private static string Escape(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            switch (ch)
            {
                case '\\':
                    sb.Append("\\\\");
                    break;
                case '"':
                    sb.Append("\\\"");
                    break;
                case '\r':
                    sb.Append("\\r");
                    break;
                case '\n':
                    sb.Append("\\n");
                    break;
                case '\t':
                    sb.Append("\\t");
                    break;
                case '\u2028':
                    sb.Append("\\u2028");
                    break;
                case '\u2029':
                    sb.Append("\\u2029");
                    break;
                case '\u0085':
                    sb.Append("\\u0085");
                    break;
                default:
                    if (ch < ' ' || ch == '\u007f')
                        sb.Append("\\u").Append(((int)ch).ToString("x4"));
                    else
                        sb.Append(ch);
                    break;
            }
        }

        return sb.ToString();
    }
}
