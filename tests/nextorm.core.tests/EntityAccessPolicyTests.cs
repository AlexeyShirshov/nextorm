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
        DataSession.ResetEntityAccessPolicyForTests();
        try
        {
            DataSession.StaticEntityAccessPolicies.Should().BeNull();

            var first = new CountingPolicy();
            var second = new OtherPolicy();
            DataSession.ConfigureEntityAccessPolicy(first);
            DataSession.ConfigureEntityAccessPolicy(second);

            // Registering the same policy type twice is a no-op (first registration wins);
            // the editable set is not visible until frozen.
            DataSession.ConfigureEntityAccessPolicy(first);
            DataSession.ConfigureEntityAccessPolicy(new CountingPolicy());
            DataSession.StaticEntityAccessPolicies.Should().BeNull();

            DataSession.RemoveEntityAccessPolicies<CountingPolicy>();
            DataSession.ConfigureEntityAccessPolicy(first);

            DataSession.ClearEntityAccessPolicies();
            DataSession.ConfigureEntityAccessPolicy(first);
            DataSession.ConfigureEntityAccessPolicy(second);

            using var context = new SqliteDataSession("Data Source=:memory:", new DataSessionBuilder());

            DataSession.StaticEntityAccessPolicies.Should().Equal(first, second);
            FluentActions.Invoking(() => DataSession.ConfigureEntityAccessPolicy(new OtherPolicy()))
                .Should().Throw<InvalidOperationException>().WithMessage("*locked in*");
            FluentActions.Invoking(() => DataSession.RemoveEntityAccessPolicies<CountingPolicy>())
                .Should().Throw<InvalidOperationException>().WithMessage("*locked in*");
            FluentActions.Invoking(() => DataSession.ClearEntityAccessPolicies())
                .Should().Throw<InvalidOperationException>().WithMessage("*locked in*");
        }
        finally
        {
            DataSession.ResetEntityAccessPolicyForTests();
        }
    }

    [Fact]
    public void DataSessionIsAllowed_AppliesFrozenStaticPoliciesPerPair()
    {
        DataSession.ResetEntityAccessPolicyForTests();
        try
        {
            DataSession.ConfigureEntityAccessPolicy(new DenyDeletePolicy());
            using var context = new SqliteDataSession("Data Source=:memory:", new DataSessionBuilder());

            context.IsAllowed(typeof(object), EntityOperation.Delete).Should().BeFalse();
            context.IsAllowed(typeof(object), EntityOperation.Select).Should().BeTrue();
        }
        finally
        {
            DataSession.ResetEntityAccessPolicyForTests();
        }
    }

    private sealed class CountingPolicy : IEntityAccessPolicy
    {
        public bool IsDenied(Type entityType, EntityOperation operation, IDataSession dataSession) => false;
    }

    private sealed class OtherPolicy : IEntityAccessPolicy
    {
        public bool IsDenied(Type entityType, EntityOperation operation, IDataSession dataSession) => false;
    }

    private sealed class DenyDeletePolicy : IEntityAccessPolicy
    {
        public bool IsDenied(Type entityType, EntityOperation operation, IDataSession dataSession) => operation == EntityOperation.Delete;
    }
}
