namespace NextORM.AotPgInlineProbe;

/// <summary>
/// Entry point of the isolated PgInline package consumer for the RID matrix. Runs the native
/// scenarios against a fresh embedded PostgreSQL instance (one engine lifetime per process) and
/// exits non-zero on the first failing scenario batch so CI cells fail on behaviour, not on build.
/// </summary>
internal static class Program
{
    private static int Main()
    {
        var dataDirectory = Path.Combine(
            Path.GetTempPath(),
            "nextorm-aot-pginlineprobe",
            Guid.NewGuid().ToString("N"));
        return PgInlineProbeScenarios.RunAll(dataDirectory);
    }
}
