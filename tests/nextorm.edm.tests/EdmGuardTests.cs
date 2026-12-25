using System.ComponentModel.DataAnnotations;
using FluentAssertions;
using NextORM.Core;
using NextORM.Edm;
using Xunit;

namespace NextORM.Edm.Tests;

public class EdmGuardTests
{
    private sealed class NullableKey
    {
        public int? Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    private sealed class Unsupported
    {
        public int Id { get; set; }
        public Version Runtime { get; set; } = new();
    }

    private sealed class WideUnsigned
    {
        public ulong Id { get; set; }
    }

    private enum HugeFlags : ulong
    {
        All = ulong.MaxValue,
    }

    private sealed class OverflowEnumThing
    {
        public int Id { get; set; }
        public HugeFlags Flags { get; set; }
    }

    private sealed class Child
    {
        public int Id { get; set; }
        public int ParentId { get; set; }
    }

    private sealed class Parent
    {
        public int Id { get; set; }

        [Relationship(ForeignKey = nameof(Child.ParentId))]
        public List<Child> Children { get; set; } = new();
    }

    private sealed class Ranged
    {
        public int Id { get; set; }
        public Range<int> Span { get; set; }
    }

    [Fact]
    public void InvalidNamespace_IsRejected_ByItsReason()
    {
        var act = () => new EdmModelBuilder("not a namespace");
        act.Should().Throw<ArgumentException>()
            .WithMessage("*not a valid OData namespace*")
            .Where(e => e.ParamName == "namespaceName");
    }

    [Fact]
    public void NullableKey_IsRejected_ByItsReason()
    {
        var act = () => EdmMetadataGenerator.Generate("Shop", typeof(NullableKey));
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*Key property 'NullableKey.Id' is nullable*");
    }

    [Fact]
    public void UnsupportedPropertyType_IsRejected_ByItsReason()
    {
        var act = () => EdmMetadataGenerator.Generate("Shop", typeof(Unsupported));
        act.Should().Throw<NotSupportedException>()
            .WithMessage("*'Unsupported.Runtime'*has no OData primitive mapping*");

        var wide = () => EdmMetadataGenerator.Generate("Shop", typeof(WideUnsigned));
        // ulong as a key has no EDM primitive wide enough; it fails loudly instead of truncating.
        wide.Should().Throw<NotSupportedException>()
            .WithMessage("*'WideUnsigned.Id'*has no OData primitive mapping*");
    }

    [Fact]
    public void EnumMemberBeyondInt64Range_IsRejected_ByItsReason()
    {
        var act = () => EdmMetadataGenerator.Generate("Shop", typeof(OverflowEnumThing));
        act.Should().Throw<NotSupportedException>()
            .WithMessage("*Enum member*HugeFlags.All*exceeds the Edm.Int64 range*");
    }

    [Fact]
    public void NavigationToUnregisteredEntity_IsRejected_ByItsReason()
    {
        var act = () => EdmMetadataGenerator.Generate("Shop", typeof(Parent));
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*Navigation 'Parent.Children'*is not registered*");
    }

    [Fact]
    public void RangePairProperty_IsRejected_ByItsReason()
    {
        var act = () => new EdmModelBuilder("Shop")
            .Entity<Ranged>(cfg =>
            {
                cfg.Property(r => r.Id).Key();
                cfg.Property(r => r.Span).RangeColumns("span_lo", "span_hi");
            })
            .Generate();
        act.Should().Throw<NotSupportedException>()
            .WithMessage("*'Ranged.Span'*range columns*has no OData representation*");
    }

    [Fact]
    public void DuplicateEntityRegistration_IsRejected_ByItsReason()
    {
        var act = () => new EdmModelBuilder("Shop")
            .Entity<Child>()
            .Entity<Child>();
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*already registered*");
    }

    [Fact]
    public void EntitySetOverrideForUnregisteredType_IsRejected_ByItsReason()
    {
        var act = () => new EdmModelBuilder("Shop")
            .Entity<Child>()
            .EntitySet("Kids", typeof(Parent))
            .Generate();
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*not registered*");
    }

    [Fact]
    public void NullArguments_AreRejected()
    {
        var nullType = () => EdmMetadataGenerator.Generate("Shop", (Type)null!);
        nullType.Should().Throw<ArgumentNullException>();

        var nullMetadata = () => new EdmModelBuilder("Shop").Entity(typeof(Child), null!);
        nullMetadata.Should().Throw<ArgumentNullException>();
    }
}
