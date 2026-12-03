namespace NextORM.Core;

/// <summary>Configures read-only CSV and XLSX sources for Nextorm.</summary>
public static class FileDataContextBuilderExtensions
{
    /// <summary>Uses a local CSV file with a header row as the source of typed queries.</summary>
    /// <param name="builder">The context builder.</param>
    /// <param name="path">The local CSV path.</param>
    /// <returns>The same context builder.</returns>
    public static DataContextBuilder UseCsv(this DataContextBuilder builder, string path)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var source = FileContext.Csv(path);
        builder.Factory = options => new FileDataContext(options, source);
        return builder;
    }

    /// <summary>Uses a local XLSX workbook as the source of typed queries. Entity table names identify worksheets.</summary>
    /// <param name="builder">The context builder.</param>
    /// <param name="path">The local XLSX path.</param>
    /// <returns>The same context builder.</returns>
    public static DataContextBuilder UseXlsx(this DataContextBuilder builder, string path)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var source = FileContext.Xlsx(path);
        builder.Factory = options => new FileDataContext(options, source);
        return builder;
    }
}
