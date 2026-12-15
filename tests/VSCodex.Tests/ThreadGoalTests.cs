// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Diagnostics;
using Newtonsoft.Json.Linq;

namespace VSCodex.Tests;

/// <summary>Checks goal provenance and exact thread routing without a live account.</summary>
public sealed class ThreadGoalTests
{
    /// <summary>Names the RPC parameters.</summary>
    private const string Parameters = "params";

    /// <summary>Bounds fixture execution.</summary>
    private const int TimeoutSeconds = 10;

    /// <summary>Counts supported actions.</summary>
    private const int ActionCount = 5;

    /// <summary>Counts invalid requests.</summary>
    private const int InvalidCount = 4;

    /// <summary>Validates explicit mutations and failure non-replay.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task GoalActionsRequireUserProvenanceAndNeverReplay()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")))
        {
            directory = directory.Parent;
        }

        string root = directory?.FullName ?? throw new DirectoryNotFoundException();
        var start = new ProcessStartInfo("node") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add(Path.Combine(root, "tests", "bridge-goals-probe.mjs"));
        start.ArgumentList.Add(Path.Combine(root, "src", "VSCodex", "Resources", "codex-bridge.mjs"));
        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(TimeoutSeconds));
        await process.WaitForExitAsync(timeout.Token);
        await Assert.That(process.ExitCode).IsEqualTo(0).Because(await errors);
        JObject result = JObject.Parse(await output);
        JArray operations = (JArray)result["operations"]!;
        await Assert.That(operations.Count).IsEqualTo(ActionCount);
        await Assert.That(operations[0]!.Value<string>("method")).IsEqualTo("thread/goal/get");
        await Assert.That(operations[0]![Parameters]!["origin"]).IsNull();
        foreach (JToken operation in operations)
        {
            await Assert.That(operation[Parameters]!.Value<string>("threadId")).IsEqualTo("exact-thread");
        }

        foreach (JToken operation in operations.Skip(1))
        {
            await Assert.That(operation[Parameters]!.Value<string>("origin")).IsEqualTo("user");
        }

        await Assert.That(operations[1]![Parameters]!.Value<string>("objective")).IsEqualTo("Finish migration");
        await Assert.That(operations[2]![Parameters]!.Value<string>("status")).IsEqualTo("paused");
        await Assert.That(operations[2]![Parameters]!["objective"]).IsNull();
        await Assert.That(operations[3]![Parameters]!.Value<string>("status")).IsEqualTo("active");
        await Assert.That(operations[4]!.Value<string>("method")).IsEqualTo("thread/goal/clear");
        await Assert.That(result.Value<int>("rejected")).IsEqualTo(InvalidCount);
        await Assert.That(result.Value<int>("invalidCalls")).IsEqualTo(0);
        await Assert.That(result.Value<int>("failedAttempts")).IsEqualTo(1);
        await Assert.That(result.Value<bool>("mismatchRejected")).IsTrue();
    }
}
