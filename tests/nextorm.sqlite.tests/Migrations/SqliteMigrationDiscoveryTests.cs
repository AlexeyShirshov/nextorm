using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using System.Reflection.Emit;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

public sealed class SqliteMigrationDiscoveryTests
{
    [Fact]
    public void Cold_discovery_preserves_equivalent_history_and_projects_only_selected_models()
    {
        var selected = NewModule();
        var table = Model(selected, "DiscoveredTable", typeof(TableAttribute), "cold_table");
        var sqlTable = Model(selected, "DiscoveredSqlTable", typeof(SqlTableAttribute), "cold_sql_table");
        var explicitModel = Model(selected, "ExplicitModel");
        var excluded = Model(selected, "UnregisteredModel");
        var outside = Model(NewModule(), "OutsideModel", typeof(TableAttribute), "outside_table");
        var models = MigrationModels.Discover([selected.Assembly, selected.Assembly], explicitModel, table);
        models.Should().BeEquivalentTo(new[] { table, sqlTable, explicitModel });
        models.Should().NotContain(excluded).And.NotContain(outside);

        var root = Directory.CreateTempSubdirectory();
        try
        {
            var sql = root.CreateSubdirectory("sql").FullName;
            var snapshots = root.CreateSubdirectory("snapshots").FullName;
            var options = new DataContextBuilder();
            var discovered = SqliteMigrationHistory.Generate(options, sql, snapshots, false, models)!.Value;
            var original = SqliteMigrationHistory.Generate(options, sql, snapshots, false, table, sqlTable, explicitModel)!.Value;
            discovered.Should().Be(original);
            discovered.Version.Should().Be(1);
            discovered.Snapshot.Should().Contain("stored_number").And.Contain("TEXT");

            using var connection = new SqliteConnection("Data Source=:memory:");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = discovered.Sql;
            command.ExecuteNonQuery();
            command.CommandText = "SELECT type FROM pragma_table_info('cold_table') WHERE name = 'stored_number'";
            command.ExecuteScalar().Should().Be("TEXT");

            var sqlPath = Path.Combine(sql, "00001_initial.sql");
            var snapshotPath = Path.Combine(snapshots, "00001_initial.snapshot.json");
            File.WriteAllText(sqlPath, original.Sql);
            File.WriteAllText(snapshotPath, original.Snapshot);
            SqliteMigrationHistory.Generate(options, sql, snapshots, false, models).Should().BeNull();
            Directory.GetFiles(sql).Should().ContainSingle().Which.Should().Be(sqlPath);
            Directory.GetFiles(snapshots).Should().ContainSingle().Which.Should().Be(snapshotPath);
            File.ReadAllText(sqlPath).Should().Be(original.Sql);
            File.ReadAllText(snapshotPath).Should().Be(original.Snapshot);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static ModuleBuilder NewModule()
        => AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(Guid.NewGuid().ToString("N")), AssemblyBuilderAccess.Run)
            .DefineDynamicModule("Models");

    private static Type Model(ModuleBuilder module, string name, Type? attribute = null, string? table = null)
    {
        var type = module.DefineType(name, TypeAttributes.Public | TypeAttributes.Sealed);
        if (attribute is not null)
            type.SetCustomAttribute(new CustomAttributeBuilder(attribute.GetConstructor([typeof(string)])!, [table!]));
        var property = type.DefineProperty("Number", PropertyAttributes.None, typeof(int), null);
        property.SetCustomAttribute(new CustomAttributeBuilder(typeof(ColumnAttribute).GetConstructor([typeof(string)])!, ["stored_number"]));
        property.SetCustomAttribute(new CustomAttributeBuilder(
            typeof(ValueConverterAttribute).GetConstructor([typeof(Type)])!, [typeof(SqliteInitialMigrationTests.NumberToText)]));
        var getter = type.DefineMethod("get_Number", MethodAttributes.Public | MethodAttributes.SpecialName, typeof(int), []);
        var body = getter.GetILGenerator();
        body.Emit(OpCodes.Ldc_I4_0);
        body.Emit(OpCodes.Ret);
        property.SetGetMethod(getter);
        var setter = type.DefineMethod("set_Number", MethodAttributes.Public | MethodAttributes.SpecialName, typeof(void), [typeof(int)]);
        setter.GetILGenerator().Emit(OpCodes.Ret);
        property.SetSetMethod(setter);
        return type.CreateType()!;
    }
}
