using System.Reflection;
using System.Text.RegularExpressions;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.SqlServer.Tests;

public sealed class VariantVariableSqlTests
{
    [Fact]
    public void SameLogicalNamesRenderDistinctVariablesAndBindTheirOwnValues()
    {
        using var context = (DataSession)SqlServerTestContext.Create();
        const string raw = "INSERT INTO #audit VALUES (@@SPID)";
        var batch = context.CreateBatchBuilder();
        var variables = SqlServerVariantVariables.For(batch);
        variables.DeclareInt("value", 303);
        variables.DeclareIntTable("rows");
        variables.InsertInt("rows", "value");
        batch.Raw(raw);
        variables.SetInt("value", 313);
        variables.UpdateIntTable("rows", "value");
        variables.ReadInt("value");
        variables.ReadIntTable("rows");

        var plan = RenderScoped(context, batch.AcrossBuckets([new("3"), new("5")]));
        plan.UseJoinedCommand.Should().BeTrue();
        plan.Statements.SelectMany(s => s.Parameters).Select(p => p.Value).Should().Equal(303, 313, 303, 313);
        plan.Results.Should().HaveCount(4);
        var declarations = Regex.Matches(plan.ToSql(), @"DECLARE (@__nv_[A-Za-z0-9_]+)")
            .Select(match => match.Groups[1].Value).ToArray();
        declarations.Should().HaveCount(4).And.OnlyHaveUniqueItems();
        foreach (var groupStart in new[] { 0, 8 })
        {
            plan.Statements[groupStart + 3].Sql.Should().Be(raw);
            plan.Statements[groupStart + 4].Sql.Should().StartWith("SET ");
            plan.Statements[groupStart + 5].Sql.Should().StartWith("UPDATE ");
        }
    }

    private static BatchPlan RenderScoped(DataSession context, BatchBuilder scoped)
    {
        var prepare = typeof(DataSession).GetMethod("PrepareVariantGroups", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var variants = new[] { new MappingVariant("3"), new MappingVariant("5") };
        var prepared = prepare.Invoke(context, [scoped.DeclarationSteps, scoped.DeclarationFactories, variants, Type.Missing])!;
        var renders = (System.Collections.IList)prepared.GetType().GetField("Item1")!.GetValue(prepared)!;
        var batch = renders[0]!.GetType().GetProperty("Batch")!.GetValue(renders[0])!;
        return (BatchPlan)batch.GetType().GetField("Item2")!.GetValue(batch)!;
    }
}
