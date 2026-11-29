using System.Reflection;
using System.Runtime.CompilerServices;
using FluentAssertions;
using NextORM.ClickHouse;
using NextORM.Core;
using NextORM.Postgres;
using Xunit;

namespace NextORM.PublicExtensibility.Tests;

/// <summary>
/// External-consumer proof for the supported extension boundary of <see cref="PostgresDialect"/> and
/// <see cref="ClickHouseDialect"/>. This assembly has no <c>InternalsVisibleTo</c> grant from
/// <c>nextorm.core</c>, <c>nextorm.postgres</c> or <c>nextorm.clickhouse</c> and subclasses both
/// dialects through their public constructors.
/// </summary>
public class ExternalDialectExtensibilityTests
{
    // ---- no friend access: metadata guard --------------------------------------------------

    [Fact]
    public void ReferencedProductionAssemblies_ShouldNotGrantInternalsVisibleToThisConsumer()
    {
        var consumerName = typeof(ExternalDialectExtensibilityTests).Assembly.GetName().Name;
        consumerName.Should().Be("nextorm.publicextensibility.tests");

        var assemblies = new[]
        {
            typeof(IDataContext).Assembly,
            typeof(PostgresDataContext).Assembly,
            typeof(ClickHouseDataContext).Assembly,
        };

        foreach (var assembly in assemblies)
        {
            var granted = assembly
                .GetCustomAttributes<InternalsVisibleToAttribute>()
                .Select(a => a.AssemblyName)
                .ToArray();

            granted.Should().NotContain(name =>
                name == consumerName
                || name.StartsWith(consumerName + ",", StringComparison.Ordinal));
        }
    }

    // ---- public constructors and unchanged defaults ----------------------------------------

    [Fact]
    public void PostgresDialectSubclass_ShouldUseThePublicParameterlessConstructor()
    {

        new CustomPostgresDialect().Should().NotBeSameAs(PostgresDialect.Instance);
    }

    [Fact]
    public void PostgresDialectSubclass_ShouldUseThePublicVersionConstructorIncludingNull()
    {
        new CustomPostgresDialect(null).SupportsSavepoints.Should().BeTrue();
        new CustomPostgresDialect(new Version(15, 0)).SupportsSavepoints.Should().BeTrue();

    }

    [Fact]
    public void ClickHouseDialectSubclass_ShouldUseThePublicParameterlessConstructor()
    {
        new CustomClickHouseDialect().Should().NotBeSameAs(ClickHouseDialect.Instance);
    }
}

/// <summary>A PostgreSQL dialect subclass created through the public constructors.</summary>
internal sealed class CustomPostgresDialect : PostgresDialect
{
    public CustomPostgresDialect()
    {
    }

    public CustomPostgresDialect(Version? serverVersion)
        : base(serverVersion)
    {
    }

}

/// <summary>A ClickHouse dialect subclass created through the public constructor.</summary>
internal sealed class CustomClickHouseDialect : ClickHouseDialect
{
}
