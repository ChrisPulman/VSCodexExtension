// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using Newtonsoft.Json.Linq;
using VSCodex.Models;

namespace VSCodex.Tests;

/// <summary>Exercises single-project workflows against the shipping bridge and an isolated App Server fixture.</summary>
public sealed class AppServerProjectWorkflowTests
{
    /// <summary>The bridge event name field.</summary>
    private const string Type = "type";

    /// <summary>The JSON-RPC method field.</summary>
    private const string Method = "method";

    /// <summary>The JSON-RPC parameters field.</summary>
    private const string Parameters = "params";

    /// <summary>The event message field.</summary>
    private const string Message = "message";

    /// <summary>Expected review dispatches including the rejected request.</summary>
    private const int ReviewCount = 2;

    /// <summary>Expected login cancellations for user cancellation and a rejected URL.</summary>
    private const int CancelCount = 2;

    /// <summary>Maximum test fixture execution time in seconds.</summary>
    private const int TimeoutSeconds = 15;

    /// <summary>Verifies the typed targets available in the composer.</summary>
    /// <param name="command">The submitted input.</param>
    /// <param name="kind">The expected target.</param>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    [Arguments("/review", "uncommittedChanges")]
    [Arguments("/review base main", "baseBranch")]
    [Arguments("/review commit abc123", "commit")]
    [Arguments(" /Review custom check memory usage ", "custom")]
    [Arguments("/review base", null)]
    public async Task ParsesExplicitReviewTargets(string command, string? kind)
    {
        await Assert.That(CodexReviewTarget.TryParse(command, out CodexReviewTarget? target)).IsTrue();
        await Assert.That(target?.Kind).IsEqualTo(kind);
    }

    /// <summary>Review final text arrives and rejected reviews do not fall back to a conversation turn.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ReviewAndPlanUseDistinctProtocolOperations()
    {
        JObject result = await RunProbeAsync();
        JToken[] requests = result["sent"]!.Where(request => request.Value<string>(Method) == "review/start").ToArray();
        await Assert.That(requests.Length).IsEqualTo(ReviewCount);
        await Assert.That(requests[0][Parameters]!["target"]!.Value<string>("sha")).IsEqualTo("f00baa");
        await Assert.That(result["review"]!.Value<string>("finalResponse")).IsEqualTo("Native review result ✓");
        await Assert.That(result.Value<string>("failedReview")).Contains("review/start unsupported");
        JToken turn = result["sent"]!.Single(request => request.Value<string>(Method) == "turn/start");
        await Assert.That(turn[Parameters]!["collaborationMode"]!.Value<string>("mode")).IsEqualTo("plan");
        await Assert.That(result["plan"]!.Value<string>("finalResponse")).IsEqualTo("Authoritative plan ✓");
    }

    /// <summary>Only the active turn contributes plan, diff, and usage data.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task ActivityIgnoresStaleUpdatesAndFormatsUsage()
    {
        JObject result = await RunProbeAsync();
        JToken events = result["emitted"]!;
        JToken plan = events.Single(item => item.Value<string>(Type) == "plan-updated");
        await Assert.That(plan.Value<string>(Message)).Contains("Read fixture diff");
        await Assert.That(events.Single(item => item.Value<string>(Type) == "turn-diff-updated").Value<string>(Message)).IsEqualTo("+fixture");
        await Assert.That(events.Single(item => item.Value<string>(Type) == "token-usage-updated").Value<string>(Message)).Contains("Total: 12");
    }

    /// <summary>Cancellation is scoped to the pending attempt and only sanitized completion events reach the client.</summary>
    /// <returns>The asynchronous assertions.</returns>
    [Test]
    public async Task AccountLoginCancelsUnsafeUrlsAndCorrelatesCompletion()
    {
        JObject result = await RunProbeAsync();
        await Assert.That(result["login"]!.Value<string>("authUrl")).StartsWith("https://auth.openai.com/");
        await Assert.That(result.Value<string>("badLogin")).Contains("unsupported sign-in URL");
        JToken[] cancellations = result["sent"]!.Where(request => request.Value<string>(Method) == "account/login/cancel").ToArray();
        await Assert.That(cancellations.Length).IsEqualTo(CancelCount);
        await Assert.That(cancellations.All(request => request[Parameters]!.Value<string>("loginId") == "pending-test")).IsTrue();
        JToken completion = result["emitted"]!.Single(item => item.Value<string>(Type) == "account-status-changed");
        await Assert.That(completion["event"]).IsNull();
    }

    /// <summary>Starts a deterministic fixture without launching Codex or the sign-in browser.</summary>
    /// <returns>The bridge results.</returns>
    private static async Task<JObject> RunProbeAsync()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")))
        {
            directory = directory.Parent;
        }

        string root = directory?.FullName ?? throw new DirectoryNotFoundException();
        ProcessStartInfo start = new("node") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add(Path.Combine(root, "tests", "fixtures", "bridge-turn-probe.mjs"));
        start.ArgumentList.Add(Path.Combine(root, "src", "VSCodex", "Resources", "codex-bridge.mjs"));
        start.ArgumentList.Add("extended");
        using Process process = Process.Start(start) ?? throw new InvalidOperationException("Cannot start the bridge fixture.");
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(TimeoutSeconds));
        await process.WaitForExitAsync(timeout.Token);
        await Assert.That(process.ExitCode).IsEqualTo(0).Because(await errors);
        return JObject.Parse(await output);
    }
}
