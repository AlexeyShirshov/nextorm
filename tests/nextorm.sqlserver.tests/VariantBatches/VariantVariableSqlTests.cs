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
        using var context = (DataContext)SqlServerTestContext.Create();
        const string raw = "INSERT INTO #audit VALUES (@@SPID)";
        var steps = new List<BatchStepSpec>();
        foreach (var variant in new[] { 3, 5 })
        {
            var batch = new VariantTemporaryBatch(context, new(variant.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            var variables = SqlServerVariantVariables.For(batch);
            variables.DeclareInt("value", variant * 100 + 3);
            variables.DeclareIntTable("rows");
            variables.InsertInt("rows", "value");
            batch.Raw(raw);
            variables.SetInt("value", variant * 100 + 13);
            variables.UpdateIntTable("rows", "value");
            variables.ReadInt("value");
            variables.ReadIntTable("rows");
            steps.AddRange(batch.Steps);
        }

        var renderer = typeof(DataContext).GetMethod("RenderVariantBatch", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var plan = (BatchPlan)renderer.Invoke(context, [steps, (IConnectionManager)context, Type.Missing, Type.Missing])!;
        plan.UseJoinedCommand.Should().BeTrue();
        plan.Statements.SelectMany(s => s.Parameters).Select(p => p.Value).Should().Equal(303, 313, 503, 513);
        plan.Results.Should().HaveCount(4);
        var declarations = Regex.Matches(plan.ToSql(), @"DECLARE (@__nv_[a-f0-9]+_[01])")
            .Select(match => match.Groups[1].Value).ToArray();
        declarations.Should().HaveCount(4).And.OnlyHaveUniqueItems();
        foreach (var groupStart in new[] { 0, 8 })
        {
            plan.Statements[groupStart + 3].Sql.Should().Be(raw);
            plan.Statements[groupStart + 4].Sql.Should().StartWith("SET ");
            plan.Statements[groupStart + 5].Sql.Should().StartWith("UPDATE ");
        }
    }
}
