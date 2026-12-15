// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Diagnostics;
using Newtonsoft.Json.Linq;
using VSCodex.Services;

namespace VSCodex.Tests;

/// <summary>Verifies account status never renders provider credentials or raw fields.</summary>
public sealed class AccountStatusTests
{
    /// <summary>Bounds deterministic bridge execution.</summary>
    private const int ProbeTimeoutSeconds = 10;

    /// <summary>Names the safe account response member.</summary>
    private const string AccountPropertyName = "account";

    /// <summary>The bridge calls only read-only account endpoints and strips extra response fields.</summary>
    /// <returns>The asynchronous assertion operation.</returns>
    [Test]
    public async Task BridgeReadsAccountWithoutRefreshingOrExposingCredentials()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")))
        {
            directory = directory.Parent;
        }

        string root = directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
        var start = new ProcessStartInfo("node") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add(Path.Combine(root, "tests", "fixtures", "bridge-account-probe.mjs"));
        start.ArgumentList.Add(Path.Combine(root, "src", "VSCodex", "Resources", "codex-bridge.mjs"));
        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(ProbeTimeoutSeconds));
        await process.WaitForExitAsync(timeout.Token);
        await Assert.That(process.ExitCode).IsEqualTo(0).Because(await errors);
        JObject result = JObject.Parse(await output);
        foreach (JToken request in (JArray)result["requests"]!)
        {
            await Assert.That(request.Value<string>("method")).IsEqualTo("account/read");
            await Assert.That(request["params"]!.Value<bool>("refreshToken")).IsFalse();
        }

        await Assert.That(result["signedIn"]![AccountPropertyName]!.ToString()).IsEqualTo(new JObject { ["type"] = "chatgpt" }.ToString());
        await Assert.That(result.Value<bool>("failure")).IsTrue();
        await Assert.That(result["provider"]!.Value<bool>("requiresOpenaiAuth")).IsFalse();
    }

    /// <summary>Known account types display only stable labels.</summary>
    /// <returns>The asynchronous assertion operation.</returns>
    [Test]
    public async Task AccountLabelsExcludeCredentialsAndPersonalFields()
    {
        JObject response = JObject.Parse("""{"account":{"type":"chatgpt","email":"private@example.test","accessToken":"secret","planType":"secret"},"requiresOpenaiAuth":true}""");
        await Assert.That(AccountStatus.Format(response)).IsEqualTo("Signed in with ChatGPT");
        response[AccountPropertyName]!["type"] = "apiKey";
        await Assert.That(AccountStatus.Format(response)).IsEqualTo("Signed in with an API key");
        response[AccountPropertyName]!["type"] = "secret";
        await Assert.That(AccountStatus.Format(response)).IsEqualTo("Account configured (unrecognized authentication type)");
    }

    /// <summary>Null accounts distinguish providers requiring OpenAI authentication.</summary>
    /// <returns>The asynchronous assertion operation.</returns>
    [Test]
    public async Task SignedOutAndProviderWithoutAuthenticationAreDistinct()
    {
        await Assert.That(AccountStatus.Format(JObject.Parse("""{"result":{"account":null,"requiresOpenaiAuth":true}}""")))
            .IsEqualTo("Signed out — sign in with the Codex CLI");
        await Assert.That(AccountStatus.Format(JObject.Parse("""{"account":null,"requiresOpenaiAuth":false}""")))
            .IsEqualTo("Provider does not require OpenAI sign-in");
        await Assert.That(AccountStatus.Format(new())).IsEqualTo("Account status unavailable");
    }
}
