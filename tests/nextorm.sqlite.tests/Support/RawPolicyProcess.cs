using System.Diagnostics;
using FluentAssertions;
using NextORM.Core;

namespace NextORM.Sqlite.Tests;

internal static class RawPolicyProcess
{
    private const string ScenarioKey = "NEXTORM_SQLITE_RAW_POLICY_TEST";
    private const string RestrictedKey = "NEXTORM_SQLITE_RAW_POLICY_TEST_RESTRICTED";

    internal static Task Run<T>(string method, Action<bool> assertions, bool bothPolicies = false)
        => Run<T>(method, restricted =>
        {
            assertions(restricted);
            return Task.CompletedTask;
        }, bothPolicies);

    internal static async Task Run<T>(string method, Func<bool, Task> assertions, bool bothPolicies = false,
        bool configureInChild = true)
    {
        var scenario = $"{typeof(T).FullName}.{method}";
        if (Environment.GetEnvironmentVariable(ScenarioKey) == scenario)
        {
            var restricted = Environment.GetEnvironmentVariable(RestrictedKey) == "1";
            if (restricted && configureInChild)
                DataContext.ConfigureRawSqlPolicy(true);
            await assertions(restricted);
            Console.WriteLine($"Completed raw policy scenario {scenario} ({restricted})");
            return;
        }

        if (bothPolicies)
            await RunChild<T>(scenario, false);
        await RunChild<T>(scenario, true);
    }

    private static async Task RunChild<T>(string scenario, bool restricted)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        info.ArgumentList.Add(typeof(T).Assembly.Location);
        info.ArgumentList.Add("-method");
        info.ArgumentList.Add(scenario);
        info.Environment[ScenarioKey] = scenario;
        info.Environment[RestrictedKey] = restricted ? "1" : "0";
        info.Environment["DOTNET_GCHeapHardLimit"] = "0x20000000";
        info.Environment["DOTNET_gcServer"] = "0";

        using var child = Process.Start(info)!;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        var output = child.StandardOutput.ReadToEndAsync(timeout.Token);
        var errors = child.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await child.WaitForExitAsync(timeout.Token);
        }
        finally
        {
            if (!child.HasExited)
                child.Kill(entireProcessTree: true);
        }

        var stdout = await output;
        var stderr = await errors;
        child.ExitCode.Should().Be(0, "the isolated runner must pass: {0}{1}", stdout, stderr);
        stdout.Should().Contain($"Completed raw policy scenario {scenario} ({restricted})",
            "the isolated runner must execute the intended assertions");
    }
}
