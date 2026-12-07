using System.Text;

namespace NextORM.Core;

internal static class FileCsvReader
{
    internal static IEnumerable<string[]> Read(string path, int maxCellChars, int maxRowChars, int maxColumns, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var reader = new StreamReader(path, new UTF8Encoding(false, true));
        var cells = new List<string>();
        var field = new StringBuilder();
        var state = FieldState.Start;
        var rowChars = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var value = reader.Read();
            if (value < 0)
            {
                if (state == FieldState.Quoted)
                    throw new InvalidDataException("Unclosed quoted CSV field.");
                if (state != FieldState.Start || cells.Count != 0)
                {
                    FinishField(cells, field, maxColumns);
                    yield return cells.ToArray();
                }
                yield break;
            }

            var ch = (char)value;
            if (state == FieldState.Quoted)
            {
                if (ch != '"')
                {
                    Append(field, ch, maxCellChars, maxRowChars, ref rowChars);
                    continue;
                }
                if (reader.Peek() == '"')
                {
                    reader.Read();
                    Append(field, ch, maxCellChars, maxRowChars, ref rowChars);
                    continue;
                }
                state = FieldState.Closed;
                continue;
            }

            switch (ch)
            {
                case ',':
                    FinishField(cells, field, maxColumns);
                    state = FieldState.Start;
                    break;
                case '\r':
                case '\n':
                    if (ch == '\r' && reader.Peek() == '\n')
                        reader.Read();
                    FinishField(cells, field, maxColumns);
                    var row = cells.ToArray();
                    cells.Clear();
                    state = FieldState.Start;
                    rowChars = 0;
                    yield return row;
                    break;
                case '"' when state == FieldState.Start:
                    state = FieldState.Quoted;
                    break;
                case '"':
                case var _ when state == FieldState.Closed:
                    throw new InvalidDataException("Unexpected character in CSV field.");
                default:
                    Append(field, ch, maxCellChars, maxRowChars, ref rowChars);
                    state = FieldState.Unquoted;
                    break;
            }
        }
    }

    private static void FinishField(List<string> cells, StringBuilder field, int maxColumns)
    {
        if (cells.Count == maxColumns)
            throw new InvalidDataException("CSV row exceeds the column limit.");
        cells.Add(field.ToString());
        field.Clear();
    }

    private static void Append(StringBuilder field, char ch, int maxCellChars, int maxRowChars, ref int rowChars)
    {
        if (field.Length == maxCellChars || rowChars == maxRowChars)
            throw new InvalidDataException("CSV cell or row exceeds the decoded width limit.");
        field.Append(ch);
        rowChars++;
    }

    private enum FieldState { Start, Unquoted, Quoted, Closed }
}
