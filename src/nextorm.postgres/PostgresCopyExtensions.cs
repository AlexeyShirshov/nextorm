using System.Globalization;
using System.Text;
using NextORM.Core;
using Npgsql;
using NpgsqlTypes;

namespace NextORM.Postgres;

/// <summary>Streams query results using PostgreSQL native COPY.</summary>
public static class PostgresCopyExtensions
{
    /// <summary>Streams the query's PostgreSQL JSON objects, one per line.</summary>
    /// <typeparam name="TEntity">The entity type selected by the query.</typeparam>
    /// <param name="builder">The PostgreSQL query to export.</param>
    /// <param name="destination">The caller-owned stream for UTF-8 JSON. It stays open.</param>
    /// <returns>A task that completes when the export has been written.</returns>
    public static Task CopyJson<TEntity>(this EntityBuilder<TEntity> builder, Stream destination)
        => builder.CopyJson(destination, forceArray: false, CancellationToken.None);

    /// <summary>Streams the query's PostgreSQL JSON objects, one per line.</summary>
    /// <typeparam name="TResult">The type projected by the query.</typeparam>
    /// <param name="query">The PostgreSQL query to export.</param>
    /// <param name="destination">The caller-owned stream for UTF-8 JSON. It stays open.</param>
    /// <returns>A task that completes when the export has been written.</returns>
    public static Task CopyJson<TResult>(this QueryCommand<TResult> query, Stream destination)
        => query.CopyJson(destination, forceArray: false, CancellationToken.None);

    /// <summary>Streams a query's projected rows as PostgreSQL JSON objects.</summary>
    /// <typeparam name="TEntity">The entity type selected by the query.</typeparam>
    /// <param name="builder">The PostgreSQL query to export.</param>
    /// <param name="destination">The caller-owned stream for UTF-8 JSON. It stays open.</param>
    /// <param name="forceArray">Whether to wrap rows in one array instead of writing one object per line.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>A task that completes when the export has been written.</returns>
    /// <exception cref="NotSupportedException">The query requires an unsupported execution form or is not running on PostgreSQL 19 or later.</exception>
    /// <param name="parameters">The positional values for <c>SqlFunctions.Parameter</c> placeholders.</param>
    public static Task CopyJson<TEntity>(this EntityBuilder<TEntity> builder, Stream destination,
        bool forceArray, CancellationToken cancellationToken, params object?[] parameters)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.ToParentCommand().CopyJson(destination, forceArray, cancellationToken, parameters);
    }

    /// <summary>Streams a query's projected rows as PostgreSQL JSON objects.</summary>
    /// <typeparam name="TResult">The type projected by the query.</typeparam>
    /// <param name="query">The PostgreSQL query to export.</param>
    /// <param name="destination">The caller-owned stream for UTF-8 JSON. It stays open.</param>
    /// <param name="forceArray">Whether to wrap rows in one array instead of writing one object per line.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <param name="parameters">The positional values for <c>SqlFunctions.Parameter</c> placeholders.</param>
    /// <returns>A task that completes when the export has been written.</returns>
    /// <exception cref="NotSupportedException">The query requires an unsupported execution form or is not running on PostgreSQL 19 or later.</exception>
    public static Task CopyJson<TResult>(this QueryCommand<TResult> query, Stream destination,
        bool forceArray, CancellationToken cancellationToken, params object?[] parameters)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(destination);
        if (query.DataContext is not PostgresDataContext context)
            throw new NotSupportedException("Native JSON COPY requires a PostgreSQL data context.");

        return context.CopyQuery(query, parameters,
            (command, template, token) => Export((NpgsqlCommand)command, template, destination, forceArray, token),
            cancellationToken);
    }

    private static async Task Export(NpgsqlCommand command, SqlParameterTemplate? template, Stream destination,
        bool forceArray, CancellationToken cancellationToken)
    {
        var connection = command.Connection!;
        if (connection.PostgreSqlVersion.Major < 19)
            throw new NotSupportedException("Native JSON COPY export requires PostgreSQL 19 or later.");

        var querySql = await BindCopyQuery(command, template, cancellationToken).ConfigureAwait(false);
        var options = forceArray ? "FORMAT JSON, FORCE_ARRAY" : "FORMAT JSON";
        using var reader = await connection.BeginTextExportAsync(
            $"COPY (\n{querySql}\n) TO STDOUT ({options})", cancellationToken).ConfigureAwait(false);
        reader.Timeout = (int)Math.Min(int.MaxValue, 1000L * command.CommandTimeout);

        var chars = new char[4096];
        var bytes = new byte[Encoding.UTF8.GetMaxByteCount(chars.Length)];
        var encoder = Encoding.UTF8.GetEncoder();
        int read;
        do
        {
            read = await reader.ReadAsync(chars.AsMemory(), cancellationToken).ConfigureAwait(false);
            var count = encoder.GetBytes(chars.AsSpan(0, read), bytes, flush: read == 0);
            if (count != 0)
                await destination.WriteAsync(bytes.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
        } while (read != 0);
    }

    private static async Task<string> BindCopyQuery(NpgsqlCommand command, SqlParameterTemplate? template,
        CancellationToken cancellationToken)
    {
        if (command.Parameters.Count == 0 && (template is null || template.BindingCount == 0))
            return command.CommandText;

        // Npgsql starts COPY with SQL text only. Let PostgreSQL quote the already-bound
        // values, and replace only the exact placeholder spans recorded by the SQL renderer.
        if (template is null || !string.Equals(template.StatementText, command.CommandText, StringComparison.Ordinal))
            throw new NotSupportedException("COPY cannot bind parameters for this query shape.");

        await using var quote = command.Connection!.CreateCommand();
        quote.Transaction = command.Transaction;
        quote.CommandTimeout = command.CommandTimeout;
        var sql = new StringBuilder("SELECT ");
        foreach (var binding in template.Bindings)
        {
            if (!command.Parameters.TryGetValue(binding.Name, out var parameter))
                throw new ArgumentException($"No value was supplied for query parameter '{binding.Name}'.");

            if (quote.Parameters.Count != 0)
                sql.Append(", ");

            var value = parameter.Clone();
            value.ParameterName = string.Empty;
            quote.Parameters.Add(value);
            var placeholder = "$" + quote.Parameters.Count.ToString(CultureInfo.InvariantCulture);
            if (value.NpgsqlDbType == NpgsqlDbType.Unknown)
            {
                sql.Append("pg_catalog.quote_nullable(").Append(placeholder).Append("::pg_catalog.text)");
            }
            else
            {
                sql.Append("(pg_catalog.quote_nullable(").Append(placeholder)
                    .Append(") || '::' || pg_catalog.pg_typeof(").Append(placeholder).Append(")::pg_catalog.text)");
            }
        }

        if (quote.Parameters.Count == 0)
            return command.CommandText;

        quote.CommandText = sql.ToString();
        var literals = new string?[template.BindingCount];
        await using (var reader = await quote.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            for (var i = 0; i < literals.Length; i++)
                literals[i] = "(" + reader.GetString(i) + ")";
        }

        return template.Compose((in SqlParameterOccurrence occurrence) => literals[occurrence.BindingId]);
    }
}
