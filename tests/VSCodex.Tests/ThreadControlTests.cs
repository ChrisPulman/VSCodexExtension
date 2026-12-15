// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Diagnostics;
using Newtonsoft.Json.Linq;

namespace VSCodex.Tests;

/// <summary>Verifies thread controls without contacting a live account.</summary>
public sealed class ThreadControlTests
{
    /// <summary>Names the RPC parameter member.</summary>
    private const string Parameters = "params";

    /// <summary>Bounds fixture execution.</summary>
    private const int TimeoutSeconds = 10;

    /// <summary>Counts supported actions.</summary>
    private const int ActionCount = 2;

    /// <summary>Counts rejected inputs.</summary>
    private const int InvalidCount = 5;

    /// <summary>Checks exact protocol shapes, user provenance, and non-replay.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task ControlsTargetCapturedThreadAndDoNotReplayUnsupportedMutations()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")))
        {
            directory = directory.Parent;
        }

        string root = directory?.FullName ?? throw new DirectoryNotFoundException();
        var start = new ProcessStartInfo("node") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add(Path.Combine(root, "tests", "fixtures", "bridge-thread-control-probe.mjs"));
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
        await Assert.That(operations[0]!.Value<string>("method")).IsEqualTo("thread/name/set");
        await Assert.That(operations[0]![Parameters]!.Value<string>("name")).IsEqualTo("Chosen title");
        await Assert.That(operations[1]!.Value<string>("method")).IsEqualTo("thread/compact/start");
        await Assert.That(operations[1]![Parameters]!["name"]).IsNull();
        foreach (JToken operation in operations)
        {
            await Assert.That(operation[Parameters]!.Value<string>("threadId")).IsEqualTo("captured-thread");
        }

        await Assert.That(result.Value<int>("rejected")).IsEqualTo(InvalidCount);
        await Assert.That(result.Value<int>("invalidCalls")).IsEqualTo(0);
        await Assert.That(result.Value<int>("failedAttempts")).IsEqualTo(1);
        await Assert.That(result.Value<string>("failure")).Contains("does not support thread/compact/start");
    }
}
