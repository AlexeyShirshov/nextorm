using System.Data.Common;
using System.Text;
using ClickHouse.Driver;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using NextORM.Core;
using Npgsql;

namespace NextORM.LINQPad;

/// <summary>
/// Writes each executed Nextorm command to the LINQPad SQL translation tab writer captured in
/// <c>InitializeContext</c>, and a sanitized copy to the driver log.
/// </summary>
/// <remarks>
/// Sensitive data is redacted by default in both output paths: string/numeric/blob literals in
/// the SQL text are replaced with <c>?</c>, bound parameter values are never shown (names
/// only), and failures are reported as structured allowlisted information (exception type
/// plus the numeric SQLite error code when available) — never free-form exception text,
/// which a SQL-oriented sanitizer cannot reliably redact. The host-facing query error
/// is likewise sanitized in both settings (<see cref="SanitizedQueryFailure"/> replaces
/// the provider exception at the executor boundary). Raw values and raw failure
/// messages appear in the SQL tab only when the connection explicitly opts in
/// (<c>ShowParameterValues</c> driver-data element); the persisted driver log is sanitized
/// even then and never receives exception messages.
/// </remarks>
internal sealed class SqlTranslationInterceptor(TextWriter writer, Action<string>? logSql = null, bool showParameterValues = false) : IQueryInterceptor
{
    private readonly TextWriter _writer = writer;
    private readonly Action<string>? _logSql = logSql;
    private readonly bool _showParameterValues = showParameterValues;
    private readonly object _gate = new();

    public void CommandExecuting(CommandEventData eventData, DbCommand command) => Write(command, null);

    public void CommandFailed(CommandEventData eventData, DbCommand command, Exception exception)
    {
        Write(command, exception);

        // The host-facing query error carries only the structured allowlisted
        // summary in BOTH settings: throwing here replaces the provider exception
        // at every executor site (the executor rethrows whatever leaves this
        // callback), so raw provider text reaches the user solely through the
        // opt-in SQL-tab sink written above — never through the host error, and
        // never through the persistent log. The original exception is not attached.
        throw SanitizedQueryFailure(exception);
    }

    /// <summary>
    /// The sanitized host-facing query error: an <see cref="InvalidOperationException"/>
    /// whose message is the structured <see cref="FormatFailureSummary"/> only —
    /// never the original provider exception, in either setting.
    /// </summary>
    internal static InvalidOperationException SanitizedQueryFailure(Exception failure)
        => new($"Nextorm query failed: {FormatFailureSummary(failure)}. The SQL translation tab shows the generated SQL.");

    private void Write(DbCommand command, Exception? failure)
    {
        lock (_gate)
        {
            try
            {
                var sanitizedSql = SanitizeSql(command.CommandText);
                _logSql?.Invoke(sanitizedSql);
                _writer.WriteLine(_showParameterValues ? command.CommandText : sanitizedSql);
                if (command.Parameters.Count > 0)
                {
                    _writer.WriteLine("  parameters: " + (_showParameterValues
                        ? string.Join(", ", command.Parameters.Cast<DbParameter>().Select(p => $"{p.ParameterName}={p.Value}"))
                        : string.Join(", ", command.Parameters.Cast<DbParameter>().Select(p => p.ParameterName))));
                }

                if (failure is not null)
                {
                    _writer.WriteLine(_showParameterValues
                        ? $"  FAILED: {failure.GetType().Name}: {failure.Message}"
                        : $"  FAILED: {FormatFailureSummary(failure)}");
                }
                _writer.Flush();
            }
            catch
            {
                // SQL visibility must never fail the user's query.
            }
        }
    }

    /// <summary>
    /// Structured, allowlisted failure summary for default diagnostics: the exception
    /// type name plus, for SQLite failures, the numeric provider error code and —
    /// for well-known codes — a fixed allowlisted phrase from
    /// <see cref="DescribeSqliteErrorCode"/> so the cause stays understandable
    /// without the numeric code alone. Free-form exception message text is never
    /// included — a SQL-oriented sanitizer cannot reliably redact arbitrary message
    /// text (unquoted values, quoted-identifier content), so the default path emits
    /// no message text at all. Raw messages remain available only through the
    /// explicit opt-in (translation tab only, never the persisted log).
    /// </summary>
    internal static string FormatFailureSummary(Exception failure)
    {
        if (failure is PostgresException postgresException)
        {
            var pgPhrase = DescribePostgresSqlState(postgresException.SqlState);
            return pgPhrase is null
                ? $"{failure.GetType().Name} (Postgres {postgresException.SqlState})"
                : $"{failure.GetType().Name} (Postgres {postgresException.SqlState}: {pgPhrase})";
        }

        if (failure is SqlException sqlException)
        {
            var sqlPhrase = DescribeSqlServerError(sqlException.Number);
            return sqlPhrase is null
                ? $"{failure.GetType().Name} (SQL Server {sqlException.Number})"
                : $"{failure.GetType().Name} (SQL Server {sqlException.Number}: {sqlPhrase})";
        }

        if (failure is MySqlException mySqlException)
        {
            var mySqlPhrase = DescribeMySqlError(mySqlException.Number);
            return mySqlPhrase is null
                ? $"{failure.GetType().Name} (MySQL {mySqlException.Number})"
                : $"{failure.GetType().Name} (MySQL {mySqlException.Number}: {mySqlPhrase})";
        }

        if (failure is ClickHouseServerException clickHouseException)
            return $"{failure.GetType().Name} (ClickHouse {clickHouseException.ErrorCode})";

        if (failure is not SqliteException sqliteException)
            return failure.GetType().Name;

        var phrase = DescribeSqliteErrorCode(sqliteException.SqliteErrorCode);
        return phrase is null
            ? $"{failure.GetType().Name} (SQLite {sqliteException.SqliteErrorCode})"
            : $"{failure.GetType().Name} (SQLite {sqliteException.SqliteErrorCode}: {phrase})";
    }

    /// <summary>
    /// Fixed, allowlisted explanation for well-known PostgreSQL SQLSTATE codes, or
    /// <see langword="null"/> when the code has no established short explanation.
    /// Phrases are constants — they never embed exception text, values, or credentials.
    /// </summary>
    internal static string? DescribePostgresSqlState(string? sqlState) => sqlState switch
    {
        "08000" => "connection exception",
        "08003" => "connection does not exist",
        "08006" => "connection failure",
        "08001" => "unable to establish a connection",
        "28000" => "invalid authorization",
        "28P01" => "invalid password",
        "3D000" => "database does not exist",
        "42501" => "insufficient privilege",
        "57P03" => "cannot connect now",
        "53300" => "too many connections",
        "42P01" => "undefined table",
        "42703" => "undefined column",
        "42601" => "syntax error",
        "23505" => "unique violation",
        "23503" => "foreign key violation",
        "23502" => "not-null violation",
        "22P02" => "invalid input value",
        "22012" => "division by zero",
        _ => null,
    };

    /// <summary>
    /// Fixed, allowlisted explanation for well-known SQL Server error numbers, or
    /// <see langword="null"/> when the code has no established short explanation.
    /// Phrases are constants — they never embed exception text, values, or credentials.
    /// </summary>
    internal static string? DescribeSqlServerError(int errorNumber) => errorNumber switch
    {
        207 => "invalid column name",
        208 => "invalid object name",
        547 => "constraint violation",
        1205 => "deadlock victim",
        2601 => "unique index violation",
        2627 => "unique constraint violation",
        4060 => "cannot open database requested",
        18456 => "login failed",
        _ => null,
    };

    /// <summary>
    /// Fixed, allowlisted explanation for well-known MySQL-family server error codes, or
    /// <see langword="null"/> when the code has no established short explanation.
    /// Phrases are constants — they never embed exception text, values, or credentials.
    /// MariaDB speaks the same wire protocol and raises the same exception type, so its
    /// failures carry the MySQL code wording here.
    /// </summary>
    internal static string? DescribeMySqlError(int errorNumber) => errorNumber switch
    {
        1045 => "access denied",
        1049 => "unknown database",
        1054 => "unknown column",
        1062 => "duplicate entry",
        1146 => "table does not exist",
        _ => null,
    };

    /// <summary>
    /// Fixed, allowlisted explanation for well-known SQLite result codes, or
    /// <see langword="null"/> when the code has no established short explanation.
    /// Phrases are constants — they never embed exception text, paths, or values.
    /// </summary>
    internal static string? DescribeSqliteErrorCode(int sqliteErrorCode) => sqliteErrorCode switch
    {
        1 => "SQL error",
        5 => "database is locked",
        6 => "database table is locked",
        8 => "attempt to write a readonly database",
        11 => "database disk image is malformed",
        14 => "unable to open database file",
        19 => "constraint violation",
        20 => "datatype mismatch",
        26 => "file is not a database",
        _ => null,
    };

    /// <summary>
    /// Replaces literal values in SQL text with <c>?</c>: single-quoted string literals
    /// (honoring the doubled-quote escape), blob literals, and standalone numeric literals.
    /// Quoted identifiers (<c>"..."</c>, <c>[...]</c>, <c>`...`</c>) and single-quoted aliases immediately
    /// following <c>AS</c> are schema names, not values, and are kept verbatim. Parameter
    /// placeholders (<c>$name</c>, <c>@name</c>) and identifiers containing digits are untouched.
    /// </summary>
    internal static string SanitizeSql(string sql)
    {
        if (string.IsNullOrEmpty(sql))
            return sql;

        var sb = new StringBuilder(sql.Length);
        string? lastWord = null;
        var i = 0;
        while (i < sql.Length)
        {
            var ch = sql[i];

            // Quoted identifiers: copy verbatim. Backticks are the MySQL-family and
            // ClickHouse identifier quoting, alongside "..." and SQL Server [...].
            if (ch is '"' or '[' or '`')
            {
                var end = SkipQuoted(sql, i, ch);
                sb.Append(sql, i, end - i);
                i = end;
                lastWord = null;
                continue;
            }

            // String literal (or blob literal X'...'): replace with ?, unless it is an AS alias.
            if (ch == '\'' || ((ch is 'x' or 'X') && i + 1 < sql.Length && sql[i + 1] == '\'' && (i == 0 || !IsIdentifierChar(sql[i - 1]))))
            {
                var quoteStart = ch == '\'' ? i : i + 1;
                var end = SkipQuoted(sql, quoteStart, '\'');
                sb.Append(string.Equals(lastWord, "as", StringComparison.OrdinalIgnoreCase) ? sql[i..end] : "?");
                i = end;
                lastWord = null;
                continue;
            }

            // Standalone numeric literal: replace with ?. Digits inside identifiers or
            // parameter names never reach here (word branch consumes them / prev-char check).
            if (char.IsDigit(ch) && (i == 0 || !(char.IsLetterOrDigit(sql[i - 1]) || sql[i - 1] is '_' or '$' or '@' or '.')))
            {
                var end = SkipNumber(sql, i);
                sb.Append('?');
                i = end;
                lastWord = null;
                continue;
            }

            if (char.IsLetter(ch) || ch == '_')
            {
                var end = i + 1;
                while (end < sql.Length && IsIdentifierChar(sql[end]))
                    end++;
                lastWord = sql[i..end];
                sb.Append(sql, i, end - i);
                i = end;
                continue;
            }

            sb.Append(ch);
            if (!char.IsWhiteSpace(ch))
                lastWord = null;
            i++;
        }

        return sb.ToString();
    }

    private static bool IsIdentifierChar(char ch) => char.IsLetterOrDigit(ch) || ch == '_';

    private static int SkipQuoted(string sql, int start, char quote)
    {
        var close = quote == '[' ? ']' : quote;
        var i = start + 1;
        while (i < sql.Length)
        {
            if (sql[i] == close)
            {
                // Doubled quote characters are escapes inside the quoted text.
                if (i + 1 < sql.Length && sql[i + 1] == close)
                {
                    i += 2;
                    continue;
                }

                return i + 1;
            }

            i++;
        }

        return sql.Length;
    }

    private static int SkipNumber(string sql, int start)
    {
        var i = start;
        while (i < sql.Length && char.IsDigit(sql[i]))
            i++;
        if (i < sql.Length && sql[i] == '.' && i + 1 < sql.Length && char.IsDigit(sql[i + 1]))
        {
            i++;
            while (i < sql.Length && char.IsDigit(sql[i]))
                i++;
        }

        if (i < sql.Length && sql[i] is 'e' or 'E')
        {
            var j = i + 1;
            if (j < sql.Length && sql[j] is '+' or '-')
                j++;
            if (j < sql.Length && char.IsDigit(sql[j]))
            {
                i = j;
                while (i < sql.Length && char.IsDigit(sql[i]))
                    i++;
            }
        }

        return i;
    }
}
