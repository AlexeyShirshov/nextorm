namespace NextORM.Core;

/// <summary>Describes one read-only local CSV file or one explicitly selected XLSX worksheet.</summary>
public sealed class FileContext
{
    private readonly string _path;
    private readonly string? _worksheet;
    internal string? ScratchRoot { get; set; }
    internal int SortBudget { get; set; } = 4 * 1024 * 1024;
    internal Action? SourceOpened { get; set; }
    internal FileSortMetrics? SortMetrics { get; set; }

    internal DirectoryInfo CreateScratch() => ScratchRoot is { } root
        ? Directory.CreateDirectory(Path.Combine(root, $".nextorm-file-{Guid.NewGuid():N}"))
        : Directory.CreateTempSubdirectory(".nextorm-file-");

    private FileContext(string path, string extension, string? worksheet)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal) ||
            path.Contains("://", StringComparison.Ordinal) ||
            !string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException($"Expected a local {extension} file.");
        _path = Path.GetFullPath(path);
        _worksheet = worksheet;
    }

    /// <summary>Creates a source over a comma-delimited file with a header row.</summary>
    /// <param name="path">The local file path.</param>
    public static FileContext Csv(string path) => new(path, ".csv", null);

    /// <summary>Creates a source over the named worksheet in an XLSX file.</summary>
    /// <param name="path">The local workbook path.</param>
    /// <param name="worksheet">The exact worksheet name, not a range or table.</param>
    public static FileContext Xlsx(string path, string worksheet)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(worksheet);
        if (worksheet.Length > 31 || worksheet.IndexOfAny(['[', ']', ':', '*', '?', '/', '\\']) >= 0)
            throw new ArgumentException("Specify a worksheet name, not a table or range reference.", nameof(worksheet));
        return new(path, ".xlsx", worksheet);
    }

    /// <summary>Creates a typed query. Writable public properties are mapped by header name.</summary>
    /// <typeparam name="T">A row model with a public parameterless constructor.</typeparam>
    public FileQuery<T> From<T>() where T : class, new() => new(this);

    internal IEnumerable<string[]> Read(string scratch, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SourceOpened?.Invoke();
        const int cellChars = 1024;
        const int rowChars = 2048;
        const int columns = 256;
        return _worksheet is null
            ? FileCsvReader.Read(_path, cellChars, rowChars, columns, cancellationToken)
            : FileXlsxReader.Read(_path, _worksheet, scratch, cellChars, rowChars, columns, cancellationToken);
    }
}
