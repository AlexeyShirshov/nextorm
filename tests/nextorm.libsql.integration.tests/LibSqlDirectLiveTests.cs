using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using FluentAssertions;
using NextORM.Core;
using NextORM.Integration.Tests;
using Xunit;

namespace NextORM.LibSql.Tests;

/// <summary>
/// Direct (non-inherited) libSQL live evidence for pairs the common suite does not cover on this
/// provider: renamed-column metadata (DMP-002), the entity access policy (DOB-005), and a
/// <c>MappingVariant</c> alternate-table read (DMP-003). The schema is seeded by
/// <see cref="LibSqlTestProvider.EnsureSeeded"/>.
/// </summary>
public sealed class LibSqlDirectLiveTests : ProviderTestSuite
{
    protected override ITestProvider Provider => LibSqlTestProvider.Instance;

    // DMP-002-LIBSQL: the CLR property DisplayName binds to the physical column physical_name.
    [Fact]
    public void RenamedColumn_MapsPropertyToPhysicalColumn()
    {
        using var db = (LibSqlDataContext)Provider.CreateContext();

        var rows = db.From<RenamedRow>()
            .Where(x => x.Id <= 2)
            .OrderBy(x => x.Id)
            .Select(x => new { x.Id, x.DisplayName })
            .ToList();

        rows.Select(r => r.DisplayName).Should().Equal("alpha", "beta");
        db.From<RenamedRow>().Where(x => x.Id == 2).Select(x => x.DisplayName).Single()
            .Should().Be("beta");
    }

    // DOB-005-LIBSQL: a plain access policy registered on the builder observes every select.
    [Fact]
    public void AddEntityAccessPolicy_RegistersAPolicyWithoutAnInterceptor()
    {
        LibSqlTestProvider.Instance.EnsureSeeded();
        var policy = new RecordingPolicy();
        using var db = (LibSqlDataContext)LibSqlTestProvider.Instance.CreateContext(
            new DataContextBuilder().AddEntityAccessPolicy(policy));

        db.From<AccessRow>().Where(x => x.Id == 1).Select(x => x.Value).ToList().Should().Equal(10);
        db.From<AccessRow>().Where(x => x.Id == 1).Select(x => x.Value).ToList().Should().Equal(10);

        policy.Requests.Should().Equal(
            (typeof(AccessRow), EntityOperation.Select),
            (typeof(AccessRow), EntityOperation.Select));
    }

    // DMP-003-LIBSQL: an explicit MappingVariant selects the alternate physical table on libSQL.
    [Fact]
    public void MappingVariant_SelectsTheAlternateTableOnLibSql()
    {
        LibSqlTestProvider.Instance.EnsureSeeded();
        var builder = new DataContextBuilder()
            .UseEntityMetadataProvider(new ScopedMetadataProvider())
            .UseVariantResolver(new FixedVariantResolver());
        using var db = (LibSqlDataContext)LibSqlTestProvider.Instance.CreateContext(builder);
        var beta = new MappingVariant("beta");

        db.From<VariantRow>(beta).Select(x => x.Name).Single().Should().Be("beta-row");
        db.From<VariantRow>().Select(x => x.Name).Single().Should().Be("alpha-row");
    }

    [SqlTable("renamed_entity")]
    private sealed class RenamedRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("physical_name")]
        public string? DisplayName { get; set; }
    }

    [SqlTable("access_entity")]
    private sealed class AccessRow
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Column("value")]
        public int Value { get; set; }
    }

    private sealed class RecordingPolicy : IEntityAccessPolicy
    {
        public List<(Type EntityType, EntityOperation Operation)> Requests { get; } = [];

        public bool IsDenied(Type entityType, EntityOperation operation, IDataContext dataContext)
        {
            Requests.Add((entityType, operation));
            return false;
        }
    }

    [SqlTable("default_rows")]
    private sealed class VariantRow
    {
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    private sealed class FixedVariantResolver : IEntityVariantResolver
    {
        public MappingVariant Resolve(Type entityType) => MappingVariant.Default;
        public MappingVariant Resolve(Type entityType, object entity) => MappingVariant.Default;
        public MappingVariant Resolve(Type entityType, IReadOnlyList<object?> keyValues) => MappingVariant.Default;
    }

    private sealed class ScopedMetadataProvider : IEntityMetadataProvider
    {
        private readonly DefaultEntityMetadataProvider _inner = new();

        public IEntityMetadata GetMetadata(Type entityType, in MappingVariant variant)
        {
            var metadata = _inner.GetMetadata(entityType, MappingVariant.Default);
            var suffix = variant.Key ?? "alpha";
            return new ScopedMetadata($"{suffix}_rows",
                metadata.Properties.Select(p => (IPropertyMetadata)new ScopedProperty(
                    p.PropertyInfo, $"{suffix}_{p.PropertyInfo.Name.ToLowerInvariant()}")).ToArray());
        }

        public string GetColumnName(PropertyInfo property, in MappingVariant variant, INamingConvention? convention)
            => $"{variant.Key ?? "alpha"}_{property.Name.ToLowerInvariant()}";
    }

    private sealed class ScopedMetadata(string tableName, IReadOnlyList<IPropertyMetadata> properties) : IEntityMetadata
    {
        public string? TableName { get; } = tableName;
        public string? Schema => null;
        public IReadOnlyList<IPropertyMetadata> Properties { get; } = properties;
    }

    private sealed class ScopedProperty(PropertyInfo property, string column) : IPropertyMetadata
    {
        public PropertyInfo PropertyInfo { get; } = property;
        public string ColumnName { get; } = column;
    }
}
