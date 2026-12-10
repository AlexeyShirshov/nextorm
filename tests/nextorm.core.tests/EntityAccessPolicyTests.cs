using FluentAssertions;
using NextORM.Core;
using NextORM.Sqlite;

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
    public void StaticPolicies_AppendReplaceAndFreezeAtFirstContext()
    {
        DataContext.ResetEntityAccessPolicyForTests();
        try
        {
            DataContext.StaticEntityAccessPolicies.Should().BeNull();

            var first = new CountingPolicy();
            var second = new OtherPolicy();
            DataContext.ConfigureEntityAccessPolicy(first);
            DataContext.ConfigureEntityAccessPolicy(second);

            // Registering the same policy type twice is a no-op (first registration wins);
            // the editable set is not visible until frozen.
            DataContext.ConfigureEntityAccessPolicy(first);
            DataContext.ConfigureEntityAccessPolicy(new CountingPolicy());
            DataContext.StaticEntityAccessPolicies.Should().BeNull();

            DataContext.RemoveEntityAccessPolicies<CountingPolicy>();
            DataContext.ConfigureEntityAccessPolicy(first);

            DataContext.ClearEntityAccessPolicies();
            DataContext.ConfigureEntityAccessPolicy(first);
            DataContext.ConfigureEntityAccessPolicy(second);

            using var context = new SqliteDataContext("Data Source=:memory:", new DataContextBuilder());

            DataContext.StaticEntityAccessPolicies.Should().Equal(first, second);
            FluentActions.Invoking(() => DataContext.ConfigureEntityAccessPolicy(new OtherPolicy()))
                .Should().Throw<InvalidOperationException>().WithMessage("*locked in*");
            FluentActions.Invoking(() => DataContext.RemoveEntityAccessPolicies<CountingPolicy>())
                .Should().Throw<InvalidOperationException>().WithMessage("*locked in*");
            FluentActions.Invoking(() => DataContext.ClearEntityAccessPolicies())
                .Should().Throw<InvalidOperationException>().WithMessage("*locked in*");
        }
        finally
        {
            DataContext.ResetEntityAccessPolicyForTests();
        }
    }

    [Fact]
    public void DataContextIsAllowed_AppliesFrozenStaticPoliciesPerPair()
    {
        DataContext.ResetEntityAccessPolicyForTests();
        try
        {
            DataContext.ConfigureEntityAccessPolicy(new DenyDeletePolicy());
            using var context = new SqliteDataContext("Data Source=:memory:", new DataContextBuilder());

            context.IsAllowed(typeof(object), EntityOperation.Delete).Should().BeFalse();
            context.IsAllowed(typeof(object), EntityOperation.Select).Should().BeTrue();
        }
        finally
        {
            DataContext.ResetEntityAccessPolicyForTests();
        }
    }

    private sealed class CountingPolicy : IEntityAccessPolicy
    {
        public bool IsDenied(Type entityType, EntityOperation operation, IDataContext dataContext) => false;
    }

    private sealed class OtherPolicy : IEntityAccessPolicy
    {
        public bool IsDenied(Type entityType, EntityOperation operation, IDataContext dataContext) => false;
    }

    private sealed class DenyDeletePolicy : IEntityAccessPolicy
    {
        public bool IsDenied(Type entityType, EntityOperation operation, IDataContext dataContext) => operation == EntityOperation.Delete;
    }
}
