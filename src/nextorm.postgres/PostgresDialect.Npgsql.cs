using NextORM.Core;

namespace NextORM.Postgres;

// Provider-specific policies. The shared partial retains the SQL rendering implementation.
public partial class PostgresDialect
{
    // Npgsql 10.0.3 appends to a batch command's internal positional parameter list whenever
    // it rewrites named placeholders. Clearing the public Parameters collection leaves that list intact.
    internal override bool RecreateParameterizedBatchCommandsOnReuse => true;

    // DateTime scalar parameters can mix timestamp and timestamptz based on Kind. One array cannot.
    internal override bool SupportsMembershipArray(Type elementType)
        => elementType == typeof(short) || elementType == typeof(int) || elementType == typeof(long)
        || elementType == typeof(uint) || elementType == typeof(bool) || elementType == typeof(decimal)
        || elementType == typeof(float) || elementType == typeof(double) || elementType == typeof(string)
        || elementType == typeof(Guid) || elementType == typeof(DateTimeOffset)
        || elementType == typeof(DateOnly) || elementType == typeof(TimeOnly) || elementType == typeof(TimeSpan);

    /// <summary>Npgsql exposes streaming <c>GetStream</c>/<c>GetTextReader</c> accessors for LOB columns.</summary>
    public override bool SupportsSequentialAccess => true;

    /// <summary>PostgreSQL has a native bulk path (<c>COPY ... FROM STDIN (FORMAT BINARY)</c>).</summary>
    public override bool SupportsBulkCopy => true;

    /// <summary>PostgreSQL batches through <c>NpgsqlBatch</c>, which wraps the commands in an implicit transaction so they share one backend.</summary>
    public override bool SupportsBatch => true;

    /// <summary>Npgsql maps <c>CommandType.StoredProcedure</c> to <c>CALL name(...)</c>, so PostgreSQL procedures (not functions) are invoked through <c>ExecuteProcedure</c>.</summary>
    public override bool SupportsStoredProcedures => true;

    /// <summary>PostgreSQL emulates a table-valued parameter with a typed array (<c>unnest</c>/<c>ANY</c>) or a JSON document (<c>jsonb_to_recordset</c>).</summary>
    public override bool SupportsTableValuedParameters => true;

    /// <summary>PostgreSQL renders join/subquery/tables-in-scope hints as one <c>/*+ ... */</c> comment.</summary>
    public override bool SupportsInlineHints => true;

    /// <summary>PostgreSQL expresses the subquery hint through the same <c>/*+ ... */</c> comment.</summary>
    public override bool SupportsSubQueryHints => true;

    /// <summary>PostgreSQL uses pgvector distance functions for exact and operators for approximate unified vector search.</summary>
    public override bool SupportsVectorSearch => true;

    /// <summary>PostgreSQL renders the <c>digest</c> (pgcrypto) and <c>sha256</c> (core) hash functions.</summary>
    public override bool SupportsCryptoFunctions => true;

    /// <summary>PostgreSQL generates random bytes through <c>pgcrypto</c>'s <c>gen_random_bytes</c>.</summary>
    public override bool SupportsCryptGenRandom => true;

    /// <summary>
    /// PostgreSQL has no statement hints in the core server; the optional <c>pg_hint_plan</c> extension
    /// reads an inline <c>/*+ ... */</c> comment. nextorm renders that comment unconditionally, because
    /// on a server without the extension it is an ordinary comment.
    /// </summary>
    public override bool SupportsQueryHints => true;

    /// <inheritdoc/>
    public override string MakeParam(string name) => $"@{name}";

    /// <inheritdoc/>
    public override string MakeCryptGenRandom(string length)
    {
        var argument = TypedNull(length, "integer");
        return $"CASE WHEN {argument} IS NULL THEN CAST(NULL AS bytea) ELSE gen_random_bytes({argument}) END";
    }

    private static partial string? ProviderTypeName(Type type) => PostgresVectorTypes.NameFor(type);
}
