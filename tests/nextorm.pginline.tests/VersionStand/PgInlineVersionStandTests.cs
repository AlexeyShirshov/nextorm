using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace NextORM.PgInline.Tests;

/// <summary>
/// Stand-only version capture for the #673 baseline live stand (redcheck-673-v3live branch
/// only; not part of the candidate tree). Records the resolved PgInline package identity of
/// the executing test run — assembly informational version and the deps.json library entry —
/// to test output and asserts the pinned 0.1.13, so a CI run of the baseline stand carries its
/// own version receipt instead of relying on the source pin alone. Pure metadata read: opens
/// no engine and needs no database.
/// </summary>
public sealed class PgInlineVersionStandTests(ITestOutputHelper output)
{
    [Fact]
    public void ResolvedPgInlineVersion_ShouldReport_0_1_13()
    {
        var assembly = typeof(global::PgInline.PgParameter).Assembly;
        var informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var depsPath = Path.Combine(AppContext.BaseDirectory, "nextorm.pginline.tests.deps.json");
        string? depsVersion = null;
        string? depsPathEntry = null;
        if (File.Exists(depsPath))
        {
            using var deps = JsonDocument.Parse(File.ReadAllText(depsPath));
            foreach (var library in deps.RootElement.GetProperty("libraries").EnumerateObject())
            {
                if (!library.Name.StartsWith("PgInline/", StringComparison.Ordinal))
                    continue;

                depsVersion = library.Name["PgInline/".Length..];
                depsPathEntry = library.Value.TryGetProperty("path", out var pathProperty)
                    ? pathProperty.GetString()
                    : null;
            }
        }

        output.WriteLine(
            $"pginline-version-stand: assembly={assembly.FullName} location={assembly.Location} " +
            $"informationalVersion={informationalVersion} depsPath={depsPath} " +
            $"depsPgInlineVersion={depsVersion} depsPgInlinePath={depsPathEntry}");

        informationalVersion.Should().Contain("0.1.13");
        depsVersion.Should().Be("0.1.13");
    }
}
