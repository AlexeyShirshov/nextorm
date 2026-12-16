using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Core.Tests;

/// <summary>
/// Trimming contract of the reflective entity mapping: the entity type flowing through the public
/// metadata entry points into <see cref="EntityMetadataBuilder{T}"/> must carry
/// <see cref="DynamicallyAccessedMemberTypes.PublicProperties"/> so Native AOT keeps the mapped
/// properties (columns and their attributes) without consumer-side roots.
/// </summary>
public class EntityMetadataTrimContractTests
{
    [Fact]
    public void EntityMetadataBuilder_GenericParameter_ShouldPreservePublicProperties()
    {
        var builderParameter = typeof(EntityMetadataBuilder<>).GetGenericArguments().Should().ContainSingle().Subject;

        PreservesPublicProperties(builderParameter).Should().BeTrue(
            "EntityMetadataBuilder<T> reflects over T's public properties; T must declare that trimming contract");
    }

    [Fact]
    public void Metadata_resolving_entry_points_ShouldPreservePublicProperties()
    {
        var entityOperations = new[] { "Update", "UpdateAsync", "Delete", "DeleteAsync" };
        var methods = typeof(DataContextExtensions)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(method => method.IsGenericMethodDefinition
                && method.GetGenericArguments().Length == 1
                && (HasEntityMetadataBuilderParameter(method)
                    || IsSingleEntityOperation(method, entityOperations)
                    || IsVariantOnlyFactory(method)))
            .ToList();

        methods.Should().NotBeEmpty("the public metadata-resolving entry points must be discoverable");

        var missing = methods
            .Where(method => !PreservesPublicProperties(method.GetGenericArguments()[0]))
            .Select(Describe)
            .ToList();
        missing.Should().BeEmpty();

        methods.Count(method => method.Name == "CreateInsertBuilder")
            .Should().Be(3, "every CreateInsertBuilder overload must carry the trimming contract");
        methods.Should().Contain(method => method.Name == "From");
        methods.Should().Contain(method => method.Name == "CreateQueryBuilder");
    }

    private static bool HasEntityMetadataBuilderParameter(MethodInfo method)
        => method.GetParameters().Any(parameter =>
            parameter.ParameterType.IsGenericType
            && parameter.ParameterType.GetGenericArguments().Any(argument =>
                argument.IsGenericType
                && argument.GetGenericTypeDefinition() == typeof(EntityMetadataBuilder<>)));

    private static bool IsSingleEntityOperation(MethodInfo method, string[] names)
        => names.Contains(method.Name)
            && method.GetParameters().Length >= 2
            && method.GetParameters()[1].ParameterType == method.GetGenericArguments()[0];

    private static bool IsVariantOnlyFactory(MethodInfo method)
        => method.Name is "CreateInsertBuilder" or "CreateBulkInsertBuilder" or "CreateMergeBuilder"
            or "CreateUpdateBuilder" or "CreateDeleteBuilder" or "CreateTruncateBuilder"
            && method.GetParameters().Length == 2
            && method.GetParameters()[1].ParameterType == typeof(global::NextORM.Core.MappingVariant);

    private static bool PreservesPublicProperties(Type genericParameter)
    {
        var attribute = genericParameter.GetCustomAttribute<DynamicallyAccessedMembersAttribute>();
        return attribute is not null
            && (attribute.MemberTypes & DynamicallyAccessedMemberTypes.PublicProperties)
                == DynamicallyAccessedMemberTypes.PublicProperties;
    }

    private static string Describe(MethodInfo method)
        => $"{method.Name}<{method.GetGenericArguments()[0].Name}>({string.Join(", ", method.GetParameters().Select(p => p.ParameterType.Name))})";
}
