using System.Globalization;

namespace NextORM.Valkey;

internal sealed record SearchRequest(
    string Index,
    string Query,
    int Offset,
    int Count,
    bool Scores,
    bool NoContent)
{
    internal IReadOnlyList<(string Path, string Alias)> Returns { get; init; } = [];
    internal IReadOnlyList<(string Path, string Alias)> JsonFields { get; init; } = [];
    internal string? Sort { get; init; }
    internal bool Descending { get; init; }
    internal ReadOnlyMemory<byte> Vector { get; init; }

    internal string[] ToArguments()
    {
        ArgumentOutOfRangeException.ThrowIfNegative(Offset);
        ArgumentOutOfRangeException.ThrowIfNegative(Count);
        var args = new List<string>(9) { "FT.SEARCH", Index, Query };
        if (Scores)
            args.Add("WITHSCORES");
        if (NoContent)
            args.Add("NOCONTENT");
        else if (Returns.Count != 0)
        {
            args.Add("RETURN");
            args.Add(checked(Returns.Count * 3).ToString(CultureInfo.InvariantCulture));
            foreach (var (path, alias) in Returns)
            {
                args.Add(path);
                args.Add("AS");
                args.Add(alias);
            }
        }

        if (Sort is { } sort)
        {
            args.Add("SORTBY");
            args.Add(sort);
            args.Add(Descending ? "DESC" : "ASC");
        }
        args.Add("LIMIT");
        args.Add(Offset.ToString(CultureInfo.InvariantCulture));
        args.Add(Count.ToString(CultureInfo.InvariantCulture));
        return [.. args];
    }
}
