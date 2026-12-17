namespace NextORM.Core;

// Physical snapshot shapes only: CLR names are never candidates for a rename.
internal static class MigrationRenames
{
    internal sealed record Column(string Name, string Type, bool Nullable, bool Key, string? Hint);
    internal sealed record Table(string Schema, string Name, Column[] Columns, string? Hint);
    internal sealed record Change(Table Source, Table Target, Column? OldColumn, Column? NewColumn);

    internal static List<Change> Resolve(Table[] previous, Table[] desired, bool ordinary,
        StringComparer comparer, string provider)
    {
        var changes = new List<Change>();
        foreach (var target in desired)
        {
            var current = Lookup(previous, target, target.Name);
            var source = current;
            if (target.Hint is { } old && current?.Hint != old)
            {
                RequireOrdinary();
                if (comparer.Equals(old, target.Name) || current is not null || Lookup(desired, target, old) is not null)
                    throw Refuse($"table '{target.Schema}.{old}' conflicts with destination '{target.Name}'");
                source = Lookup(previous, target, old) ?? throw Refuse($"missing table '{target.Schema}.{old}'");
                if (changes.Any(c => ReferenceEquals(c.Source, source)))
                    throw Refuse($"table '{target.Schema}.{old}' is mapped to more than one destination");
                changes.Add(new(source, target, null, null));
            }
            foreach (var column in target.Columns)
            {
                if (column.Hint is not { } oldColumn)
                    continue;
                if (source is null)
                    throw Refuse($"missing table '{target.Schema}.{target.Name}' for column '{oldColumn}'");
                var present = source.Columns.FirstOrDefault(c => comparer.Equals(c.Name, column.Name));
                if (present?.Hint == oldColumn)
                    continue;
                RequireOrdinary();
                if (present is not null || comparer.Equals(oldColumn, column.Name)
                    || target.Columns.Any(c => comparer.Equals(c.Name, oldColumn)))
                    throw Refuse($"column '{target.Schema}.{target.Name}.{oldColumn}' conflicts with destination '{column.Name}'");
                var original = source.Columns.FirstOrDefault(c => comparer.Equals(c.Name, oldColumn))
                    ?? throw Refuse($"missing column '{target.Schema}.{target.Name}.{oldColumn}'");
                if (original.Type != column.Type || original.Nullable != column.Nullable || original.Key != column.Key)
                    throw Refuse($"incompatible column shape for '{target.Schema}.{target.Name}.{oldColumn}'");
                if (changes.Any(c => ReferenceEquals(c.OldColumn, original)))
                    throw Refuse($"column '{target.Schema}.{target.Name}.{oldColumn}' is mapped to more than one destination");
                changes.Add(new(source, target, original, column));
            }
        }
        return changes;

        Table? Lookup(Table[] tables, Table scope, string name) =>
            tables.FirstOrDefault(t => comparer.Equals(t.Schema, scope.Schema) && comparer.Equals(t.Name, name));
        void RequireOrdinary()
        {
            if (!ordinary)
                throw Refuse("explicit rename is only supported in ordinary non-removal migrations");
        }
        NotSupportedException Refuse(string cause) => new($"{provider} explicit rename: {cause}.");
    }

    internal static (string Table, string Column) Apply(List<Change> changes, string schema, string table, string column)
    {
        var currentTable = table;
        var currentColumn = column;
        foreach (var change in changes)
        {
            if (change.Source.Schema != schema || change.Source.Name != table)
                continue;
            if (change.OldColumn is null)
                currentTable = change.Target.Name;
            else if (change.OldColumn.Name == column)
                currentColumn = change.NewColumn!.Name;
        }
        return (currentTable, currentColumn);
    }
}
