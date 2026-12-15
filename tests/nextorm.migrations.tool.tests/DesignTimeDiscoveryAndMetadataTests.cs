using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using System.Reflection.Emit;
using FluentAssertions;
using NextORM.Core;
using NextORM.Sqlite;

namespace NextORM.Migrations.Tool.Tests;

/// <summary>
/// The design-time package reuses the Core discovery contract, and the explicit model list keeps
/// accepting an unannotated POCO without registration. Offline generation follows discovery without
/// editing a factory when a model is added to the scanned assembly.
/// </summary>
public sealed class DesignTimeDiscoveryAndMetadataTests
{
    [Fact]
    public void Core_and_design_time_discovery_share_the_scope_and_generate_a_new_model_without_factory_edit()
    {
        var first = NewModule();
        var table = AnnotatedModel(first, "FirstModel", typeof(TableAttribute), "first_table");
        var unmarked = UnmarkedModel(first, "UnmarkedModel");
        var abstractModel = AnnotatedAbstractModel(first, "AbstractModel", typeof(TableAttribute), "abstract_table");
        var openGeneric = AnnotatedOpenGenericModel(first, "GenericModel", typeof(TableAttribute), "generic_table");
        var second = NewModule();
        var sqlTable = AnnotatedModel(second, "SecondModel", typeof(SqlTableAttribute), "second_table");
        var explicitModel = UnmarkedModel(NewModule(), "ExplicitModel");

        var coreModels = EntityMetadataModels.Discover(
            [first.Assembly, second.Assembly, first.Assembly],
            explicitModel, table);
        var designModels = MigrationModels.Discover(
            [first.Assembly, second.Assembly, first.Assembly],
            explicitModel, table);

        var expected = new[] { explicitModel, table, sqlTable };
        coreModels.Should().BeEquivalentTo(expected);
        coreModels.Should().OnlyHaveUniqueItems();
        coreModels.Should().NotContain(unmarked).And.NotContain(abstractModel).And.NotContain(openGeneric);
        designModels.Should().BeEquivalentTo(coreModels, options => options.WithStrictOrdering());
        designModels.Should().OnlyHaveUniqueItems();

        var metadata = EntityMetadataModels.Initialize(
            [first.Assembly, second.Assembly],
            explicitModel, table);
        metadata.Keys.Should().BeEquivalentTo(expected);
        metadata[explicitModel].TableName.Should().Be("ExplicitModel");
        metadata[table].TableName.Should().Be("first_table");
        metadata[sqlTable].TableName.Should().Be("second_table");

        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var options = new DataContextBuilder();

            var initial = SqliteMigrationHistory.Generate(options, sql, snapshots, false, designModels);
            initial.Should().NotBeNull();
            var migration = initial!.Value;
            migration.Version.Should().Be(1);
            migration.Sql.Should().Contain("first_table")
                .And.Contain("second_table")
                .And.Contain("ExplicitModel")
                .And.NotContain("abstract_table")
                .And.NotContain("UnmarkedModel");

            File.WriteAllText(Path.Combine(sql, "00001_initial.sql"), migration.Sql);
            File.WriteAllText(Path.Combine(snapshots, "00001_initial.snapshot.json"), migration.Snapshot);

            // A new annotated type is added to the scanned assembly; the same discovery call picks it up.
            var added = AnnotatedModel(first, "AddedModel", typeof(TableAttribute), "third_table");
            var updatedModels = MigrationModels.Discover([first.Assembly, second.Assembly], explicitModel, table);
            updatedModels.Should().Contain(added);

            var followUp = SqliteMigrationHistory.Generate(options, sql, snapshots, false, updatedModels);
            followUp.Should().NotBeNull();
            var next = followUp!.Value;
            next.Version.Should().Be(2);
            next.Sql.Should().Contain("third_table");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void InitializeFromMetadata_initializes_metadata_and_returns_only_annotated_plus_explicit_models()
    {
        var first = NewModule();
        var table = AnnotatedModel(first, "InitFirstModel", typeof(TableAttribute), "init_first_table");
        var unmarked = UnmarkedModel(first, "InitUnmarkedModel");
        var abstractModel = AnnotatedAbstractModel(first, "InitAbstractModel", typeof(TableAttribute), "init_abstract_table");
        var openGeneric = AnnotatedOpenGenericModel(first, "InitGenericModel", typeof(TableAttribute), "init_generic_table");
        var second = NewModule();
        var sqlTable = AnnotatedModel(second, "InitSecondModel", typeof(SqlTableAttribute), "init_second_table");
        var explicitModel = UnmarkedModel(NewModule(), "InitExplicitModel");

        // Fresh dynamic types: no metadata has been published for them yet.
        DataContextCache.Metadata.ContainsKey(table).Should().BeFalse();

        var models = MigrationModels.InitializeFromMetadata(
            [first.Assembly, second.Assembly, first.Assembly],
            explicitModel, table);

        models.Should().Contain([explicitModel, table, sqlTable]);
        models.Should().OnlyHaveUniqueItems();
        models.Should().NotContain(unmarked).And.NotContain(abstractModel).And.NotContain(openGeneric);

        // Preliminary initialization published metadata for the annotated-plus-explicit scope.
        DataContextCache.Metadata.ContainsKey(table).Should().BeTrue();
        DataContextCache.Metadata[table].TableName.Should().Be("init_first_table");
        DataContextCache.Metadata[sqlTable].TableName.Should().Be("init_second_table");
        DataContextCache.Metadata[explicitModel].TableName.Should().Be("InitExplicitModel");
        DataContextCache.Metadata.ContainsKey(unmarked).Should().BeFalse();

        var published = DataContextCache.Metadata[table];
        var repeated = MigrationModels.InitializeFromMetadata(
            [first.Assembly, second.Assembly],
            explicitModel, table);
        repeated.Should().Contain([explicitModel, table, sqlTable]);
        DataContextCache.Metadata[table].Should().BeSameAs(published);
    }

    [Fact]
    public void InitializeFromMetadata_returns_everything_already_published_in_metadata()
    {
        // A fluent mapping published before the call (here by a static constructor) and an
        // entity the caller initialized beforehand are already in the metadata, so the
        // factory variant must return them even though neither is annotated nor explicit.
        using (var context = new InMemoryDataContext())
        {
            context.From<FluentPreRegisteredModel>(mapping =>
                mapping.Table("fluent_pre_registered_table"));
        }

        EntityMetadataModels.Initialize([typeof(ManuallyAddedModel)]);

        _ = StaticCtorFluentModel.Marker;

        var models = MigrationModels.InitializeFromMetadata([]);

        models.Should().Contain(typeof(FluentPreRegisteredModel));
        models.Should().Contain(typeof(ManuallyAddedModel));
        models.Should().Contain(typeof(StaticCtorFluentModel));
        models.Should().OnlyHaveUniqueItems();
        DataContextCache.Metadata[typeof(FluentPreRegisteredModel)].TableName
            .Should().Be("fluent_pre_registered_table");
        DataContextCache.Metadata[typeof(StaticCtorFluentModel)].TableName
            .Should().Be("static_ctor_fluent_table");
    }

    [Fact]
    public void Explicit_model_list_keeps_an_unannotated_poco_working_and_never_auto_discovers_it()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var migrationDirectory = root.CreateSubdirectory("sql").FullName;
            var snapshotDirectory = root.CreateSubdirectory("snapshots").FullName;
            ExplicitPocoFactory.MigrationDirectory = migrationDirectory;
            ExplicitPocoFactory.SnapshotDirectory = snapshotDirectory;
            var designTime = new ExplicitPocoFactory().CreateMigrationDesignTime();

            designTime.Models.Should().ContainSingle().Which.Should().Be(typeof(PlainExportModel));
            designTime.Options.Should().BeOfType<DataContextBuilder>();
            designTime.Settings.Provider.Should().Be(MigrationProviderKind.Sqlite);

            var generated = SqliteMigrationHistory.Generate(
                designTime.Options,
                designTime.Settings.MigrationDirectory,
                designTime.Settings.SnapshotDirectory,
                designTime.Settings.RemoveObjects,
                designTime.Models.ToArray());

            generated.Should().NotBeNull();
            generated!.Value.Version.Should().Be(1);
            generated.Value.Sql.Should().Contain("PlainExportModel").And.Contain("Quantity");

            // Even after the explicit POCO was resolved and generated, assembly discovery must not
            // promote it: arbitrary unmarked types stay out of the model scope.
            var discovered = MigrationModels.Discover([typeof(PlainExportModel).Assembly]);
            discovered.Should().NotContain(typeof(PlainExportModel));
            EntityMetadataModels.Discover([typeof(PlainExportModel).Assembly])
                .Should().NotContain(typeof(PlainExportModel));
            MigrationModels.Discover([], typeof(PlainExportModel))
                .Should().Equal(typeof(PlainExportModel));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static ModuleBuilder NewModule()
        => AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(Guid.NewGuid().ToString("N")), AssemblyBuilderAccess.Run)
            .DefineDynamicModule("Models");

    private static Type AnnotatedModel(ModuleBuilder module, string name, Type attributeType, string tableName)
    {
        var type = module.DefineType(name, TypeAttributes.Public | TypeAttributes.Sealed);
        SetTableAttribute(type, attributeType, tableName);
        AddQuantityProperty(type);
        return type.CreateType()!;
    }

    private static Type AnnotatedAbstractModel(ModuleBuilder module, string name, Type attributeType, string tableName)
    {
        var type = module.DefineType(name, TypeAttributes.Public | TypeAttributes.Abstract);
        SetTableAttribute(type, attributeType, tableName);
        return type.CreateType()!;
    }

    private static Type AnnotatedOpenGenericModel(ModuleBuilder module, string name, Type attributeType, string tableName)
    {
        var type = module.DefineType(name, TypeAttributes.Public | TypeAttributes.Sealed);
        type.DefineGenericParameters("T");
        SetTableAttribute(type, attributeType, tableName);
        return type.CreateType()!;
    }

    private static Type UnmarkedModel(ModuleBuilder module, string name)
    {
        var type = module.DefineType(name, TypeAttributes.Public | TypeAttributes.Sealed);
        AddQuantityProperty(type);
        return type.CreateType()!;
    }

    private static void SetTableAttribute(TypeBuilder type, Type attributeType, string tableName)
    {
        var constructor = attributeType.GetConstructor([typeof(string)])
            ?? throw new InvalidOperationException($"No string constructor on {attributeType}.");
        type.SetCustomAttribute(new CustomAttributeBuilder(constructor, [tableName]));
    }

    private static void AddQuantityProperty(TypeBuilder type)
    {
        var property = type.DefineProperty("Quantity", PropertyAttributes.None, typeof(int), null);
        property.SetCustomAttribute(new CustomAttributeBuilder(
            typeof(ColumnAttribute).GetConstructor([typeof(string)])!, ["quantity"]));
        var getter = type.DefineMethod("get_Quantity", MethodAttributes.Public | MethodAttributes.SpecialName, typeof(int), []);
        var body = getter.GetILGenerator();
        body.Emit(OpCodes.Ldc_I4_0);
        body.Emit(OpCodes.Ret);
        property.SetGetMethod(getter);
        var setter = type.DefineMethod("set_Quantity", MethodAttributes.Public | MethodAttributes.SpecialName, typeof(void), [typeof(int)]);
        setter.GetILGenerator().Emit(OpCodes.Ret);
        property.SetSetMethod(setter);
    }
}

public sealed class ExplicitPocoFactory : IMigrationDesignTimeFactory
{
    public static string MigrationDirectory { get; set; } = string.Empty;
    public static string SnapshotDirectory { get; set; } = string.Empty;

    public MigrationDesignTime CreateMigrationDesignTime() => new(
        new DataContextBuilder(),
        [typeof(PlainExportModel)],
        new MigrationToolSettings(MigrationProviderKind.Sqlite, MigrationDirectory, SnapshotDirectory));
}

public sealed class PlainExportModel
{
    public int Quantity { get; set; }
}

public sealed class FluentPreRegisteredModel
{
    public int Id { get; set; }
}

public sealed class ManuallyAddedModel
{
    public int Id { get; set; }
}

public sealed class StaticCtorFluentModel
{
    public static readonly int Marker = 42;

    static StaticCtorFluentModel()
    {
        using var context = new InMemoryDataContext();
        context.From<StaticCtorFluentModel>(mapping =>
            mapping.Table("static_ctor_fluent_table"));
    }

    public int Id { get; set; }
}
