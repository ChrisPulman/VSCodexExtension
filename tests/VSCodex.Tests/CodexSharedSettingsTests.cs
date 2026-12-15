// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VSCodex.Models;
using VSCodex.Services;

namespace VSCodex.Tests;

/// <summary>Verifies that shared settings retain the Codex source of truth.</summary>
public sealed class CodexSharedSettingsTests
{
    /// <summary>Codex settings override older local settings and are omitted from the local JSON.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task SharedSettingsAreNotDuplicated()
    {
        const string source = """
            'model' = 'org-model'
            approval_policy = 'on-failure'
            [mcp_servers.tools]
            command = 'dnx'
            """;
        ExtensionSettings settings = new() { DefaultModel = "local-model" };
        var shared = CodexSharedSettings.Apply(source, settings);
        var local = CodexSharedSettings.LocalSettings(settings, shared);

        await Assert.That(settings.DefaultModel).IsEqualTo("org-model");
        await Assert.That(settings.DefaultApprovalPolicy).IsEqualTo(ApprovalPolicy.OnFailure);
        await Assert.That(local.ContainsKey(nameof(ExtensionSettings.DefaultModel))).IsFalse();
        await Assert.That(local.ContainsKey(nameof(ExtensionSettings.DefaultApprovalPolicy))).IsFalse();
        await Assert.That(local.ContainsKey(nameof(ExtensionSettings.DefaultFailoverModel))).IsTrue();
    }

    /// <summary>Option edits preserve comments and unrelated configuration tables.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task UpdatesOnlySpecifiedKeys()
    {
        const string source = """
            # global config
            model = 'old-model' # shared model

            [mcp_servers.tools]
            command = 'dnx' # installed tool
            """;
        Dictionary<string, string> changes = new() { ["model"] = "custom-model", ["model_reasoning_effort"] = "high" };
        string result = CodexSharedSettings.Update(source, changes);
        ExtensionSettings settings = new();
        _ = CodexSharedSettings.Apply(result, settings);

        await Assert.That(settings.DefaultModel).IsEqualTo("custom-model");
        await Assert.That(settings.DefaultReasoningEffort).IsEqualTo("high");
        await Assert.That(result.Contains("# shared model", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("command = 'dnx' # installed tool", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Native profiles own the runtime policy and reject legacy permission changes.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task NativeProfileOwnsPermissions()
    {
        const string source = """
            default_permissions = "project-permissions"
            [permissions.project-permissions]
            """;
        ExtensionSettings settings = new();
        var shared = CodexSharedSettings.Apply(source, settings);
        Dictionary<string, string> changes = new() { ["sandbox_mode"] = "workspace-write" };

        await Assert.That(settings.UseNativeCodexPermissions).IsTrue();
        await Assert.That(shared.Contains(nameof(ExtensionSettings.DefaultSandboxMode))).IsTrue();
        await Assert.That(() => CodexSharedSettings.Update(source, changes)).Throws<InvalidOperationException>();
    }
}
