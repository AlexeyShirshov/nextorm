using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace NextORM.Core;

internal static class FileXlsxReader
{
    private const string Spreadsheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string StrictSpreadsheet = "http://purl.oclc.org/ooxml/spreadsheetml/main";
    private const string Relationship = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string StrictRelationship = "http://purl.oclc.org/ooxml/officeDocument/relationships";
    private const string PackageRelationship = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const int MaxDirectoryBytes = 256 * 1024;
    private const int MaxEntries = 512;

    internal static IEnumerable<string[]> Read(string path, string worksheet, string scratch,
        int maxCellChars, int maxRowChars, int maxColumns, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var input = File.OpenRead(path);
        CheckDirectory(input, cancellationToken);
        using var package = new ZipArchive(input, ZipArchiveMode.Read);
        var workbook = FindRelationship(package, "", null, "officeDocument", cancellationToken) ??
            throw new InvalidDataException("The XLSX package does not identify a workbook.");
        var sheetId = FindSheet(package, workbook, worksheet, cancellationToken);
        var sheet = FindRelationship(package, workbook, sheetId, "worksheet", cancellationToken) ??
            throw new InvalidDataException($"'{worksheet}' does not identify an XLSX worksheet.");
        var strings = FindRelationship(package, workbook, null, "sharedStrings", cancellationToken);

        using var offsets = strings is null ? null : OpenScratch(scratch);
        using var data = strings is null ? null : OpenScratch(scratch);
        var buffer = new char[1024];
        if (strings is not null && offsets is not null && data is not null)
            IndexStrings(package, strings, offsets, data, maxCellChars, buffer, cancellationToken);

        using var reader = OpenPart(package, sheet);
        reader.MoveToContent();
        if (!Is(reader, "worksheet"))
            throw new InvalidDataException($"'{worksheet}' does not identify an XLSX worksheet.");
        var rowNumber = 0L;
        var sheetDataDepth = -1;
        while (Step(reader, cancellationToken))
        {
            if (reader.Depth == 1 && Is(reader, "sheetData") && !reader.IsEmptyElement)
                sheetDataDepth = reader.Depth;
            else if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == sheetDataDepth)
                sheetDataDepth = -1;
            else if (sheetDataDepth >= 0 && reader.Depth == sheetDataDepth + 1 && Is(reader, "row"))
            {
                rowNumber = long.TryParse(reader.GetAttribute("r"), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                    && number > 0 ? number : checked(rowNumber + 1);
                using var row = reader.ReadSubtree();
                yield return ReadRow(row, worksheet, rowNumber, offsets, data, maxCellChars, maxRowChars, maxColumns, buffer, cancellationToken);
            }
        }
    }

    private static string[] ReadRow(XmlReader reader, string worksheet, long rowNumber, FileStream? offsets, FileStream? data,
        int maxCellChars, int maxRowChars, int maxColumns, char[] buffer, CancellationToken token)
    {
        var cells = new List<string>();
        var remaining = maxRowChars;
        while (Step(reader, token))
        {
            if (reader.Depth != 1 || !Is(reader, "c"))
                continue;
            var address = reader.GetAttribute("r");
            var column = address is null ? cells.Count : GetColumn(address);
            if (column < cells.Count || column >= maxColumns)
                throw new InvalidDataException($"Invalid, out-of-order or oversized cell reference '{address}' in worksheet '{worksheet}'.");
            while (cells.Count < column)
                cells.Add(string.Empty);
            using var cell = reader.ReadSubtree();
            var text = ReadCell(cell, worksheet, address ?? FormatAddress(column, rowNumber), offsets, data, maxCellChars, buffer, token);
            if (text.Length > remaining)
                throw new InvalidDataException($"A row in worksheet '{worksheet}' exceeds the configured character limit.");
            remaining -= text.Length;
            cells.Add(text);
        }
        return cells.ToArray();
    }

    private static string ReadCell(XmlReader reader, string worksheet, string address, FileStream? offsets, FileStream? data,
        int limit, char[] buffer, CancellationToken token)
    {
        Step(reader, token);
        var type = reader.GetAttribute("t");
        string? value = null;
        string? inline = null;
        var formula = false;
        while (Step(reader, token))
        {
            if (reader.Depth != 1)
                continue;
            if (Is(reader, "f"))
                formula = true;
            else if (Is(reader, "v"))
            {
                using var node = reader.ReadSubtree();
                var text = new StringBuilder();
                AppendText(node, text, type == "s" ? 20 : limit, buffer, token);
                value = text.ToString();
            }
            else if (type == "inlineStr" && Is(reader, "is"))
            {
                using var node = reader.ReadSubtree();
                inline = ReadRichText(node, limit, buffer, token);
            }
        }
        if (formula && (value is null || (value.Length == 0 && type != "str")))
            throw new InvalidDataException($"Formula in worksheet '{worksheet}', cell {address}, has no cached result.");
        if (type == "e" && value is not null)
            throw new InvalidDataException($"Worksheet '{worksheet}', cell {address}, contains Excel error '{value}'.");
        if (type == "s" && value is not null)
            return ReadSharedString(offsets, data, value, limit);
        if (type == "b" && value is not null)
        {
            value = value switch
            {
                "0" => "false",
                "1" => "true",
                _ => throw new InvalidDataException($"Invalid Boolean in worksheet '{worksheet}', cell {address}.")
            };
            if (value.Length > limit)
                throw CellTooWide();
        }
        return inline ?? value ?? string.Empty;
    }

    private static void IndexStrings(ZipArchive package, string part, FileStream offsets, FileStream data,
        int limit, char[] buffer, CancellationToken token)
    {
        using var reader = OpenPart(package, part);
        reader.MoveToContent();
        if (!Is(reader, "sst"))
            throw new InvalidDataException("The XLSX shared-string part is invalid.");
        using var writer = new BinaryWriter(data, Encoding.UTF8, leaveOpen: true);
        Span<byte> offset = stackalloc byte[sizeof(long)];
        while (Step(reader, token))
        {
            if (reader.Depth != 1 || !Is(reader, "si"))
                continue;
            using var item = reader.ReadSubtree();
            var text = ReadRichText(item, limit, buffer, token);
            BinaryPrimitives.WriteInt64LittleEndian(offset, data.Position);
            offsets.Write(offset);
            writer.Write(text);
        }
    }

    private static string ReadSharedString(FileStream? offsets, FileStream? data, string value, int limit)
    {
        if (offsets is null || data is null ||
            !long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var index) || index >= offsets.Length / sizeof(long))
            throw new InvalidDataException("An XLSX cell has an invalid shared-string index.");
        Span<byte> offset = stackalloc byte[sizeof(long)];
        offsets.Position = index * sizeof(long);
        offsets.ReadExactly(offset);
        data.Position = BinaryPrimitives.ReadInt64LittleEndian(offset);
        using var reader = new BinaryReader(data, Encoding.UTF8, leaveOpen: true);
        var text = reader.ReadString();
        return text.Length <= limit ? text : throw CellTooWide();
    }

    private static string ReadRichText(XmlReader reader, int limit, char[] buffer, CancellationToken token)
    {
        var result = new StringBuilder();
        var run = false;
        while (Step(reader, token))
        {
            if (reader.Depth == 1)
                run = Is(reader, "r") && !reader.IsEmptyElement;
            if ((reader.Depth == 1 || (reader.Depth == 2 && run)) && Is(reader, "t"))
            {
                using var text = reader.ReadSubtree();
                AppendText(text, result, limit, buffer, token);
            }
        }
        return result.ToString();
    }

    private static void AppendText(XmlReader reader, StringBuilder target, int limit, char[] buffer, CancellationToken token)
    {
        while (Step(reader, token))
        {
            if (reader.Depth != 1)
                continue;
            if (reader.NodeType == XmlNodeType.Element)
                throw new InvalidDataException("An XLSX cell contains unexpected nested markup.");
            if (reader.NodeType is not (XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace))
                continue;
            int count;
            while ((count = reader.ReadValueChunk(buffer, 0, buffer.Length)) != 0)
            {
                token.ThrowIfCancellationRequested();
                if (count > limit - target.Length)
                    throw CellTooWide();
                target.Append(buffer, 0, count);
            }
        }
    }

    private static InvalidDataException CellTooWide() => new("An XLSX cell exceeds the configured character limit.");

    private static string FindSheet(ZipArchive package, string part, string worksheet, CancellationToken token)
    {
        using var reader = OpenPart(package, part);
        reader.MoveToContent();
        if (Is(reader, "workbook"))
        {
            var sheets = false;
            while (Step(reader, token))
            {
                if (reader.Depth == 1)
                    sheets = Is(reader, "sheets");
                if (sheets && reader.Depth == 2 && Is(reader, "sheet") && reader.GetAttribute("name") == worksheet)
                    return reader.GetAttribute("id", Relationship) ?? reader.GetAttribute("id", StrictRelationship) ??
                        throw new InvalidDataException($"Worksheet '{worksheet}' has no XLSX relationship ID.");
            }
        }
        throw new InvalidDataException($"Worksheet '{worksheet}' was not found in the XLSX workbook.");
    }

    private static string? FindRelationship(ZipArchive package, string part, string? id, string type, CancellationToken token)
    {
        var slash = part.LastIndexOf('/') + 1;
        var relationships = part[..slash] + "_rels/" + part[slash..] + ".rels";
        using var reader = OpenPart(package, relationships);
        while (Step(reader, token))
        {
            if (reader.Depth != 1 || reader.NodeType != XmlNodeType.Element || reader.LocalName != "Relationship" ||
                reader.NamespaceURI != PackageRelationship || (id is not null && reader.GetAttribute("Id") != id))
                continue;
            var kind = reader.GetAttribute("Type");
            if (kind != Relationship + "/" + type && kind != StrictRelationship + "/" + type)
                continue;
            var target = reader.GetAttribute("Target");
            var packageRoot = new Uri("https://xlsx.invalid/");
            if (reader.GetAttribute("TargetMode") is not (null or "Internal") || string.IsNullOrEmpty(target) ||
                target.StartsWith("//", StringComparison.Ordinal) || target.Contains('\\') ||
                !Uri.TryCreate(new Uri(packageRoot, part), target, out var resolved) ||
                !packageRoot.IsBaseOf(resolved) || resolved.Query.Length != 0 || resolved.Fragment.Length != 0)
                throw new InvalidDataException($"Invalid XLSX {type} relationship target.");
            return Uri.UnescapeDataString(resolved.AbsolutePath[1..]);
        }
        return null;
    }

    private static XmlDictionaryReader OpenPart(ZipArchive package, string part)
    {
        var entry = package.GetEntry(part) ?? throw new InvalidDataException($"XLSX part '{part}' was not found.");
        var stream = entry.Open();
        try
        {
            // These quotas bound workbook XML bookkeeping independently of row/string counts.
            return XmlDictionaryReader.CreateTextReader(stream, new XmlDictionaryReaderQuotas
            {
                MaxDepth = 32,
                MaxBytesPerRead = 16 * 1024,
                MaxNameTableCharCount = 16 * 1024,
                MaxStringContentLength = 16 * 1024
            });
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private static FileStream OpenScratch(string scratch) => new(Path.Combine(scratch, Guid.NewGuid().ToString("N")),
        FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose);

    private static bool Is(XmlReader reader, string localName) => reader.NodeType == XmlNodeType.Element &&
        reader.LocalName == localName && reader.NamespaceURI is Spreadsheet or StrictSpreadsheet;

    private static bool Step(XmlReader reader, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return reader.Read();
    }

    private static int GetColumn(string address)
    {
        var index = 0;
        var column = 0;
        while (index < address.Length && address[index] is >= 'A' and <= 'Z')
        {
            column = column * 26 + address[index++] - 'A' + 1;
            if (column > 16_384)
                return -1;
        }
        return index > 0 && long.TryParse(address.AsSpan(index), NumberStyles.None, CultureInfo.InvariantCulture, out var row) && row > 0
            ? column - 1 : -1;
    }

    private static string FormatAddress(int column, long row)
    {
        var name = "";
        for (var n = column + 1; n > 0; n = (n - 1) / 26)
            name = (char)('A' + (n - 1) % 26) + name;
        return name + row.ToString(CultureInfo.InvariantCulture);
    }

    private static void CheckDirectory(Stream input, CancellationToken token)
    {
        // ZipArchive retains all directory entries. Validate the actual header count and extent before opening it.
        var tail = new byte[(int)Math.Min(input.Length, 22 + ushort.MaxValue)];
        input.Position = input.Length - tail.Length;
        input.ReadExactly(tail);
        Span<byte> header = stackalloc byte[46];
        for (var i = tail.Length - 22; i >= 0; i--)
        {
            var end = tail.AsSpan(i);
            if (BinaryPrimitives.ReadUInt32LittleEndian(end) != 0x06054b50 ||
                BinaryPrimitives.ReadUInt16LittleEndian(end[20..]) != end.Length - 22)
                continue;
            var entries = BinaryPrimitives.ReadUInt16LittleEndian(end[10..]);
            var size = BinaryPrimitives.ReadUInt32LittleEndian(end[12..]);
            var start = BinaryPrimitives.ReadUInt32LittleEndian(end[16..]);
            var endPosition = input.Length - tail.Length + i;
            if (BinaryPrimitives.ReadUInt32LittleEndian(end[4..]) != 0 ||
                BinaryPrimitives.ReadUInt16LittleEndian(end[8..]) != entries || entries > MaxEntries || size > MaxDirectoryBytes ||
                (long)start + size != endPosition)
                break;
            if (endPosition >= 20)
            {
                input.Position = endPosition - 20;
                input.ReadExactly(header[..sizeof(uint)]);
                if (BinaryPrimitives.ReadUInt32LittleEndian(header) == 0x07064b50)
                    break;
            }
            // Reject competing signatures that ZipArchive's backwards search could choose instead.
            for (var j = i + 1; j <= tail.Length - sizeof(uint); j++)
            {
                if (BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(j)) == 0x06054b50)
                    throw new InvalidDataException("The XLSX ZIP directory is ambiguous.");
            }
            input.Position = start;
            for (var entry = 0; entry < entries; entry++)
            {
                token.ThrowIfCancellationRequested();
                if (endPosition - input.Position < header.Length)
                    throw new InvalidDataException("The XLSX ZIP directory is truncated.");
                input.ReadExactly(header);
                if (BinaryPrimitives.ReadUInt32LittleEndian(header) != 0x02014b50)
                    throw new InvalidDataException("The XLSX ZIP directory is invalid.");
                input.Position += BinaryPrimitives.ReadUInt16LittleEndian(header[28..]) +
                    BinaryPrimitives.ReadUInt16LittleEndian(header[30..]) + BinaryPrimitives.ReadUInt16LittleEndian(header[32..]);
            }
            if (input.Position == endPosition)
                return;
            break;
        }
        throw new InvalidDataException("The XLSX ZIP directory is invalid, uses ZIP64, or exceeds the workbook bookkeeping limits.");
    }
}
