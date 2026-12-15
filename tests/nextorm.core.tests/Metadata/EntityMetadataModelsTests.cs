using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using System.Reflection.Emit;
using FluentAssertions;
using NextORM.Core;
using Variant = NextORM.Core.MappingVariant;

namespace NextORM.Core.Tests.Metadata;

/// <summary>
/// The offline model-scope contract: discovery composes explicit types with annotated types from the
/// supplied assemblies without consulting the metadata cache, and initialization resolves the selected
/// types through the ordinary metadata publication paths without a context or a database.
/// </summary>
[Collection("Query cache controls")] // reads/configures the process-wide metadata cache and startup registry
public sealed class EntityMetadataModelsTests : IDisposable
{
    public EntityMetadataModelsTests()
    {
        EntityMetadataStartup.ResetForTesting();
        DataContextCache.Clear();
    }

    public void Dispose()
    {
        EntityMetadataStartup.ResetForTesting();
        DataContextCache.Clear();
    }

    [Fact]
    public void Discover_and_initialize_should_compose_explicit_and_annotated_types_from_multiple_assemblies()
    {
        var first = NewModule();
        var table = AnnotatedClass(first, "TableModel", typeof(TableAttribute), "table_model");
        var sqlTable = AnnotatedClass(first, "SqlTableModel", typeof(SqlTableAttribute), "sql_table_model");
        var tableInterface = AnnotatedInterface(first, "ITableModel", typeof(TableAttribute), "table_interface");
        var unmarked = UnmarkedClass(first, "UnmarkedModel");
        var abstractModel = AnnotatedAbstractClass(first, "AbstractModel", typeof(TableAttribute), "abstract_model");
        var openGeneric = AnnotatedOpenGenericClass(first, "GenericModel", typeof(TableAttribute), "generic_model");
        var structModel = AnnotatedStruct(first, "StructModel", typeof(TableAttribute), "struct_model");
        var second = NewModule();
        var secondTable = AnnotatedClass(second, "SecondModel", typeof(SqlTableAttribute), "second_model");
        var explicitOutside = UnmarkedClass(NewModule(), "ExplicitModel");

        var expected = new[] { explicitOutside, table, sqlTable, tableInterface, secondTable };

        var discovered = EntityMetadataModels.Discover(
            [first.Assembly, second.Assembly, first.Assembly],
            explicitOutside, table, explicitOutside);

        discovered.Should().BeEquivalentTo(expected);
        discovered.Should().OnlyHaveUniqueItems();
        discovered.Should().NotContain(unmarked)
            .And.NotContain(abstractModel)
            .And.NotContain(openGeneric)
            .And.NotContain(structModel);

        var initialized = EntityMetadataModels.Initialize(
            [first.Assembly, second.Assembly],
            explicitOutside, table);

        initialized.Keys.Should().BeEquivalentTo(expected);
        initialized[explicitOutside].TableName.Should().Be("ExplicitModel");
        initialized[table].TableName.Should().Be("table_model");
        initialized[sqlTable].TableName.Should().Be("sql_table_model");
        initialized[tableInterface].TableName.Should().Be("table_interface");
        initialized[secondTable].TableName.Should().Be("second_model");
    }

    [Fact]
    public void Composition_should_ignore_cached_types_and_stay_stable_across_cache_expiry()
    {
        var module = NewModule();
        var annotated = AnnotatedClass(module, "CachedAnnotated", typeof(TableAttribute), "cached_annotated");
        var poco = UnmarkedClass(module, "CachedPoco");
        var explicitModel = UnmarkedClass(NewModule(), "ExplicitPoco");

        // Simulate an ordinary lazy resolution of an unmarked POCO into the process-wide cache.
        new DefaultEntityMetadataProvider().GetMetadata(poco, Variant.Default);
        DataContextCache.Metadata.ContainsKey(poco).Should().BeTrue();

        var scope = new[] { explicitModel, annotated };
        var before = EntityMetadataModels.Discover([module.Assembly], explicitModel);
        before.Should().BeEquivalentTo(scope);
        before.Should().NotContain(poco);

        var previous = DataContextCache.CacheSlidingExpiration;
        try
        {
            DataContextCache.CacheSlidingExpiration = TimeSpan.FromMilliseconds(10);
            DataContextCache.Clear();

            var warm = EntityMetadataModels.Initialize([module.Assembly], explicitModel);
            warm.Keys.Should().BeEquivalentTo(scope);
            warm.Should().NotContainKey(poco);
            warm[explicitModel].TableName.Should().Be("ExplicitPoco");
            warm[annotated].TableName.Should().Be("cached_annotated");

            DataContextCache.ExpireTimedEntriesForTesting();
            DataContextCache.Metadata.ContainsKey(annotated).Should().BeFalse();

            var afterExpiry = EntityMetadataModels.Initialize([module.Assembly], explicitModel);
            afterExpiry.Keys.Should().BeEquivalentTo(scope);
            afterExpiry.Should().NotContainKey(poco);
            afterExpiry[annotated].TableName.Should().Be("cached_annotated");

            var after = EntityMetadataModels.Discover([module.Assembly], explicitModel);
            after.Should().BeEquivalentTo(scope);
        }
        finally
        {
            DataContextCache.CacheSlidingExpiration = previous;
        }
    }

    [Fact]
    public void Initialize_should_resolve_explicit_and_annotated_types_without_a_query_or_database()
    {
        var plain = typeof(PlainPoco);
        DataContextCache.Metadata.ContainsKey(plain).Should().BeFalse();

        var initialized = EntityMetadataModels.Initialize([typeof(DiscoveredModel), plain]);

        initialized.Keys.Should().BeEquivalentTo(new[] { typeof(DiscoveredModel), plain });
        initialized[typeof(DiscoveredModel)].TableName.Should().Be("discovered_models");
        initialized[plain].TableName.Should().Be(nameof(PlainPoco));
        initialized[plain].Properties.Select(property => property.PropertyInfo.Name)
            .Should().Contain([nameof(PlainPoco.Id), nameof(PlainPoco.Name)]);

        DataContextCache.Metadata.TryGetValue(plain, out var cached).Should().BeTrue();
        cached.Should().BeSameAs(initialized[plain]);
        new DefaultEntityMetadataProvider().GetMetadata(typeof(DiscoveredModel), Variant.Default)
            .Should().BeSameAs(initialized[typeof(DiscoveredModel)]);

        var repeated = EntityMetadataModels.Initialize([typeof(DiscoveredModel), plain]);
        repeated[plain].Should().BeSameAs(initialized[plain]);
        repeated[typeof(DiscoveredModel)].Should().BeSameAs(initialized[typeof(DiscoveredModel)]);
    }

    [Fact]
    public void Initialize_should_reapply_startup_and_generated_metadata_after_cache_expiry()
    {
        var startupInvocations = 0;
        EntityMetadataStartup.Register<StartupExpiryEntity>(builder =>
        {
            Interlocked.Increment(ref startupInvocations);
            builder.HasQueryFilter(entity => !entity.IsDeleted);
        });
        var registered = GeneratedEntityMetadata.Register(typeof(GeneratedExpiryEntity), () => new EntityMetadataDescriptor
        {
            TableName = "generated_expiry",
            TypeName = nameof(GeneratedExpiryEntity),
            Properties =
            [
                new EntityPropertyDescriptor { Property = typeof(GeneratedExpiryEntity).GetProperty(nameof(GeneratedExpiryEntity.Id))!, ColumnName = "id" },
                new EntityPropertyDescriptor { Property = typeof(GeneratedExpiryEntity).GetProperty(nameof(GeneratedExpiryEntity.IsDeleted))!, ColumnName = "is_deleted" },
            ],
        }.Build());
        registered.Should().BeTrue();

        var previous = DataContextCache.CacheSlidingExpiration;
        try
        {
            DataContextCache.CacheSlidingExpiration = TimeSpan.FromMilliseconds(10);

            var first = EntityMetadataModels.Initialize([typeof(StartupExpiryEntity), typeof(GeneratedExpiryEntity)]);
            first[typeof(StartupExpiryEntity)].Filters.Should().ContainSingle();
            first[typeof(GeneratedExpiryEntity)].TableName.Should().Be("generated_expiry");
            startupInvocations.Should().Be(1);

            DataContextCache.ExpireTimedEntriesForTesting();

            var afterExpiry = EntityMetadataModels.Initialize([typeof(StartupExpiryEntity), typeof(GeneratedExpiryEntity)]);
            afterExpiry[typeof(StartupExpiryEntity)].Should().NotBeSameAs(first[typeof(StartupExpiryEntity)]);
            afterExpiry[typeof(StartupExpiryEntity)].Filters.Should().ContainSingle(
                "startup registration applies to the fresh publication independent of cache expiry");
            afterExpiry[typeof(GeneratedExpiryEntity)].TableName.Should().Be(
                "generated_expiry", "the generated registry survives cache expiry");
            startupInvocations.Should().Be(2);
        }
        finally
        {
            DataContextCache.CacheSlidingExpiration = previous;
        }
    }

    [Fact]
    public void Initialize_should_preserve_a_published_fluent_mapping()
    {
        using var context = new InMemoryDataContext();
        context.From<FluentInitEntity>(mapping =>
        {
            mapping.Table("fluent_init_table");
            mapping.Property(entity => entity.Id).HasColumnName("fluent_id");
        });
        DataContextCache.Metadata.ContainsKey(typeof(FluentInitEntity)).Should().BeTrue();

        var initialized = EntityMetadataModels.Initialize([typeof(FluentInitEntity)]);

        var metadata = initialized[typeof(FluentInitEntity)];
        metadata.TableName.Should().Be("fluent_init_table");
        metadata.Properties.Should().ContainSingle(property => property.PropertyInfo.Name == nameof(FluentInitEntity.Id))
            .Which.ColumnName.Should().Be("fluent_id");
        metadata.Should().BeSameAs(DataContextCache.Metadata[typeof(FluentInitEntity)]);
    }

    [Fact]
    public void Initialize_should_use_the_configured_provider_and_variant()
    {
        var provider = new RecordingMetadataProvider();
        var resolver = new FixedVariantResolver(new Variant("tenant-a"));
        var options = new DataContextBuilder()
            .UseEntityMetadataProvider(provider)
            .UseVariantResolver(resolver);

        var initialized = EntityMetadataModels.Initialize([typeof(VariantEntity)], options);
        provider.Requests.Should().ContainSingle().Which.Should().Be(new Variant("tenant-a"));
        initialized[typeof(VariantEntity)].TableName.Should().Be("variant_entity_tenant-a");

        var explicitVariant = new Variant("tenant-b");
        var explicitResult = EntityMetadataModels.Initialize([typeof(VariantEntity)], options, explicitVariant);
        provider.Requests.Should().HaveCount(2);
        provider.Requests[1].Should().Be(explicitVariant);
        explicitResult[typeof(VariantEntity)].TableName.Should().Be("variant_entity_tenant-b");

        var variant = new Variant("tenant-c");
        var defaultProvider = EntityMetadataModels.Initialize([typeof(VariantEntity)], variant);
        defaultProvider[typeof(VariantEntity)].Should().BeSameAs(
            new DefaultEntityMetadataProvider().GetMetadata(typeof(VariantEntity), variant));
    }

    [Fact]
    public void Initialize_should_be_idempotent_and_concurrent_safe()
    {
        var invocations = 0;
        EntityMetadataStartup.Register<ConcurrentInitEntity>(builder =>
        {
            Interlocked.Increment(ref invocations);
            builder.HasQueryFilter(entity => !entity.IsDeleted);
        });

        var results = new IReadOnlyDictionary<Type, IEntityMetadata>[32];
        Parallel.For(0, results.Length, index =>
            results[index] = EntityMetadataModels.Initialize([typeof(ConcurrentInitEntity)]));

        invocations.Should().Be(1);
        results.Should().OnlyContain(result => ReferenceEquals(
            result[typeof(ConcurrentInitEntity)], results[0][typeof(ConcurrentInitEntity)]));

        var repeated = EntityMetadataModels.Initialize([typeof(ConcurrentInitEntity)]);
        repeated[typeof(ConcurrentInitEntity)].Should().BeSameAs(results[0][typeof(ConcurrentInitEntity)]);
        invocations.Should().Be(1);
    }

    [Fact]
    public void Discover_and_initialize_should_report_invalid_inputs_and_metadata_errors()
    {
        FluentActions.Invoking(() => EntityMetadataModels.Discover(null!, typeof(PlainPoco)))
            .Should().Throw<ArgumentNullException>().WithParameterName("assemblies");
        FluentActions.Invoking(() => EntityMetadataModels.Discover(Array.Empty<Assembly>(), (Type)null!))
            .Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => EntityMetadataModels.Discover([null!]))
            .Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => EntityMetadataModels.Initialize((IEnumerable<Type>)null!))
            .Should().Throw<ArgumentNullException>().WithParameterName("models");
        FluentActions.Invoking(() => EntityMetadataModels.Initialize(new Type[] { null! }))
            .Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => EntityMetadataModels.Initialize([typeof(PlainPoco)], null!))
            .Should().Throw<ArgumentNullException>().WithParameterName("options");

        FluentActions.Invoking(() => EntityMetadataModels.Initialize([typeof(OpenGenericEntity<>)], Variant.Default))
            .Should().Throw<ArgumentException>().WithMessage("*OpenGenericEntity*");

        var invalid = FluentActions.Invoking(() => EntityMetadataModels.Initialize([typeof(InvalidPrecisionEntity)]))
            .Should().Throw<InvalidOperationException>().Which;
        invalid.Message.Should().Contain(nameof(InvalidPrecisionEntity)).And.Contain("scale");
        invalid.InnerException.Should().NotBeNull();
    }

    private static ModuleBuilder NewModule()
        => AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(Guid.NewGuid().ToString("N")), AssemblyBuilderAccess.Run)
            .DefineDynamicModule("Models");

    private static Type AnnotatedClass(ModuleBuilder module, string name, Type attributeType, string tableName)
    {
        var type = module.DefineType(name, TypeAttributes.Public | TypeAttributes.Sealed);
        SetTableAttribute(type, attributeType, tableName);
        AddNumberProperty(type);
        return type.CreateType()!;
    }

    private static Type AnnotatedInterface(ModuleBuilder module, string name, Type attributeType, string tableName)
    {
        var type = module.DefineType(name, TypeAttributes.Public | TypeAttributes.Interface | TypeAttributes.Abstract);
        SetTableAttribute(type, attributeType, tableName);
        return type.CreateType()!;
    }

    private static Type AnnotatedAbstractClass(ModuleBuilder module, string name, Type attributeType, string tableName)
    {
        var type = module.DefineType(name, TypeAttributes.Public | TypeAttributes.Abstract);
        SetTableAttribute(type, attributeType, tableName);
        return type.CreateType()!;
    }

    private static Type AnnotatedOpenGenericClass(ModuleBuilder module, string name, Type attributeType, string tableName)
    {
        var type = module.DefineType(name, TypeAttributes.Public | TypeAttributes.Sealed);
        type.DefineGenericParameters("T");
        SetTableAttribute(type, attributeType, tableName);
        return type.CreateType()!;
    }

    private static Type AnnotatedStruct(ModuleBuilder module, string name, Type attributeType, string tableName)
    {
        var type = module.DefineType(name, TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.SequentialLayout, typeof(ValueType));
        SetTableAttribute(type, attributeType, tableName);
        type.DefineField("Value", typeof(int), FieldAttributes.Public);
        return type.CreateType()!;
    }

    private static Type UnmarkedClass(ModuleBuilder module, string name)
    {
        var type = module.DefineType(name, TypeAttributes.Public | TypeAttributes.Sealed);
        AddNumberProperty(type);
        return type.CreateType()!;
    }

    private static void SetTableAttribute(TypeBuilder type, Type attributeType, string tableName)
    {
        var constructor = attributeType.GetConstructor([typeof(string)])
            ?? throw new InvalidOperationException($"No string constructor on {attributeType}.");
        type.SetCustomAttribute(new CustomAttributeBuilder(constructor, [tableName]));
    }

    private static void AddNumberProperty(TypeBuilder type)
    {
        var property = type.DefineProperty("Number", PropertyAttributes.None, typeof(int), null);
        property.SetCustomAttribute(new CustomAttributeBuilder(
            typeof(ColumnAttribute).GetConstructor([typeof(string)])!, ["number"]));
        var getter = type.DefineMethod("get_Number", MethodAttributes.Public | MethodAttributes.SpecialName, typeof(int), []);
        var body = getter.GetILGenerator();
        body.Emit(OpCodes.Ldc_I4_0);
        body.Emit(OpCodes.Ret);
        property.SetGetMethod(getter);
        var setter = type.DefineMethod("set_Number", MethodAttributes.Public | MethodAttributes.SpecialName, typeof(void), [typeof(int)]);
        setter.GetILGenerator().Emit(OpCodes.Ret);
        property.SetSetMethod(setter);
    }

    [Table("discovered_models")]
    private sealed class DiscoveredModel
    {
        public int Id { get; set; }
    }

    private sealed class PlainPoco
    {
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    [Table("fluent_init")]
    private sealed class FluentInitEntity
    {
        public int Id { get; set; }
    }

    [Table("startup_expiry")]
    private sealed class StartupExpiryEntity
    {
        public int Id { get; set; }
        public bool IsDeleted { get; set; }
    }

    private sealed class GeneratedExpiryEntity
    {
        public int Id { get; set; }
        public bool IsDeleted { get; set; }
    }

    [Table("concurrent_init")]
    private sealed class ConcurrentInitEntity
    {
        public int Id { get; set; }
        public bool IsDeleted { get; set; }
    }

    [Table("variant_entity")]
    private sealed class VariantEntity
    {
        public int Id { get; set; }
    }

    [Table("invalid_precision")]
    private sealed class InvalidPrecisionEntity
    {
        [DecimalPrecision(10, -1)]
        public decimal Amount { get; set; }
    }

    private sealed class OpenGenericEntity<T>
    {
        public int Id { get; set; }
    }

    private sealed class RecordingMetadataProvider : IEntityMetadataProvider
    {
        private readonly DefaultEntityMetadataProvider _inner = new();

        public List<Variant> Requests { get; } = [];

        public IEntityMetadata GetMetadata(Type entityType, in Variant variant)
        {
            Requests.Add(variant);
            var metadata = _inner.GetMetadata(entityType, variant);
            return new RenamedMetadata(
                metadata,
                variant.Key is null ? metadata.TableName : $"{metadata.TableName}_{variant.Key}");
        }

        public string GetColumnName(PropertyInfo property, in Variant variant, INamingConvention? convention)
            => _inner.GetColumnName(property, variant, convention);
    }

    private sealed class RenamedMetadata(IEntityMetadata inner, string? tableName) : IEntityMetadata
    {
        public IReadOnlyList<IPropertyMetadata> Properties => inner.Properties;
        public string? TableName { get; } = tableName;
        public string? Schema => inner.Schema;
        public bool IsTableNameAuto => inner.IsTableNameAuto;
        public IPropertyMetadata? DynamicColumnsStore => inner.DynamicColumnsStore;
        public IReadOnlyList<IQueryFilterMetadata> Filters => inner.Filters;
        public IReadOnlyList<IRelationshipMetadata> Relationships => inner.Relationships;
    }

    private sealed class FixedVariantResolver(Variant variant) : IEntityVariantResolver
    {
        public Variant Resolve(Type entityType) => variant;
        public Variant Resolve(Type entityType, object entity) => variant;
        public Variant Resolve(Type entityType, IReadOnlyList<object?> keyValues) => variant;
    }
}
