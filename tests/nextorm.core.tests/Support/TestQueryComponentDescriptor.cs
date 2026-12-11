namespace NextORM.Core.Tests;

/// <summary>
/// Minimal immutable descriptor for the prepared-component IR tests. Its structural identity is the
/// (discriminator, hash) pair, so a test can drive the hash partition and the exact comparison
/// independently.
/// </summary>
internal sealed class TestQueryComponentDescriptor(string discriminator, int structuralHash)
    : IQueryComponentDescriptor
{
    public Type Slot => typeof(TestQueryComponentDescriptor);

    public Type ComponentType => typeof(TestQueryComponentDescriptor);

    public QueryComponentContribution Contribution => QueryComponentContribution.AdditivePredicate;

    public string Discriminator => discriminator;

    public int StructuralHash => structuralHash;

    public bool StructurallyEquals(IQueryComponentDescriptor? other)
        => other is TestQueryComponentDescriptor descriptor
            && descriptor.StructuralHash == structuralHash
            && string.Equals(descriptor.Discriminator, discriminator, StringComparison.Ordinal);
}
