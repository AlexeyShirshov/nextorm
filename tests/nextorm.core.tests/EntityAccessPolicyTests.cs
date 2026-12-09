using FluentAssertions;
using NextORM.Core;

namespace NextORM.Core.Tests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class EntityAccessPolicyCollection
{
    public const string Name = "EntityAccessPolicy";
}

[Collection(EntityAccessPolicyCollection.Name)]
public sealed class EntityAccessPolicyTests
{
    [Fact]
    public void ConfigureEntityAccessPolicy_IsProcessWideAndOneShot()
    {
        DataContext.ResetEntityAccessPolicyForTests();
        try
        {
            DataContext.StaticEntityAccessPolicy.Should().BeNull();

            var policy = new CountingPolicy();
            DataContext.ConfigureEntityAccessPolicy(policy);

            DataContext.StaticEntityAccessPolicy.Should().BeSameAs(policy);
            FluentActions.Invoking(() => DataContext.ConfigureEntityAccessPolicy(policy))
                .Should().Throw<InvalidOperationException>().WithMessage("*already set*");
        }
        finally
        {
            DataContext.ResetEntityAccessPolicyForTests();
        }
    }

    private sealed class CountingPolicy : IEntityAccessPolicy
    {
        public bool IsAllowed(Type entityType, EntityOperation operation, IDataContext dataContext) => true;
    }
}
