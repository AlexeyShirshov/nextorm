namespace NextORM.Core;

/// <summary>
/// The binding layout of a statement whose SQL must be rendered before looking up its plan.
/// The owning key compares the SQL text separately. The factory contains no invocation values.
/// </summary>
internal sealed class RenderedSqlPlanShape(
    PreparedCommandFactory factory,
    SqlParameterTemplate? template,
    bool sequentialAccess) : IEquatable<RenderedSqlPlanShape>
{
    internal PreparedCommandFactory Factory { get; } = factory;
    internal SqlParameterTemplate? Template { get; } = template;
    private bool SequentialAccess { get; } = sequentialAccess;

    public bool Equals(RenderedSqlPlanShape? other)
        => ReferenceEquals(this, other)
            || other is not null
            && SequentialAccess == other.SequentialAccess
            && Factory.CommandTimeout == other.Factory.CommandTimeout
            && Factory.Seeds.SequenceEqual(other.Factory.Seeds)
            && (Template is null
                ? other.Template is null
                : other.Template is not null
                    && Template.Bindings.SequenceEqual(other.Template.Bindings)
                    && Template.Occurrences.SequenceEqual(other.Template.Occurrences));

    public override bool Equals(object? obj) => Equals(obj as RenderedSqlPlanShape);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(SequentialAccess);
        hash.Add(Factory.CommandTimeout);
        foreach (var seed in Factory.Seeds)
            hash.Add(seed);
        if (Template is { } template)
        {
            foreach (var binding in template.Bindings)
                hash.Add(binding);
            foreach (var occurrence in template.Occurrences)
                hash.Add(occurrence);
        }

        return hash.ToHashCode();
    }
}
