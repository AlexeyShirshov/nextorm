namespace NextORM.Core;

/// <summary>Describes a read-only local CSV file or XLSX workbook.</summary>
public sealed class FileContext
{
    private static readonly DefaultEntityMetadataProvider DefaultMetadataProvider = new();
    private readonly string _path;
    private readonly bool _isWorkbook;
    internal string? ScratchRoot { get; set; }
    internal int SortBudget { get; set; } = 4 * 1024 * 1024;
    internal Action? SourceOpened { get; set; }
    internal FileSortMetrics? SortMetrics { get; set; }

    internal DirectoryInfo CreateScratch() => ScratchRoot is { } root
        ? Directory.CreateDirectory(Path.Combine(root, $".nextorm-file-{Guid.NewGuid():N}"))
        : Directory.CreateTempSubdirectory(".nextorm-file-");

    private FileContext(string path, string extension)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal) ||
            path.Contains("://", StringComparison.Ordinal) ||
            !string.Equals(Path.GetExtension(path), extension, StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException($"Expected a local {extension} file.");
        _path = Path.GetFullPath(path);
        _isWorkbook = extension == ".xlsx";
    }

    /// <summary>Creates a source over a comma-delimited file with a header row.</summary>
    /// <param name="path">The local file path.</param>
    public static FileContext Csv(string path) => new(path, ".csv");

    /// <summary>Creates a source over an XLSX workbook. Entity table names identify worksheets.</summary>
    /// <param name="path">The local workbook path.</param>
    public static FileContext Xlsx(string path) => new(path, ".xlsx");

    /// <summary>Creates a typed query. Writable public properties are mapped by header name.</summary>
    /// <typeparam name="T">A row model with a public parameterless constructor.</typeparam>
    public FileQuery<T> From<T>() where T : class, new() => From<T>(DefaultMetadataProvider);

    internal FileQuery<T> From<T>(IEntityMetadataProvider metadataProvider) where T : class, new()
    {
        if (!_isWorkbook)
            return new(this, null);

        var worksheet = metadataProvider.GetMetadata(typeof(T), MappingVariant.Default).TableName;
        if (string.IsNullOrWhiteSpace(worksheet) || worksheet.Length > 31 ||
            worksheet.IndexOfAny(['[', ']', ':', '*', '?', '/', '\\']) >= 0)
            throw new InvalidOperationException($"Table mapping '{worksheet}' for '{typeof(T).Name}' must be a worksheet name.");

        return new(this, worksheet);
    }

    internal IEnumerable<string[]> Read(string? worksheet, string scratch, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SourceOpened?.Invoke();
        const int cellChars = 1024;
        const int rowChars = 2048;
        const int columns = 256;
        return worksheet is null
            ? FileCsvReader.Read(_path, cellChars, rowChars, columns, cancellationToken)
            : FileXlsxReader.Read(_path, worksheet, scratch, cellChars, rowChars, columns, cancellationToken);
    }
}
