// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Tomlyn.Parsing;
using Tomlyn.Syntax;
using VSCodex.Models;

namespace VSCodex.Services;

/// <summary>Maps VSCodex controls to their canonical keys in the Codex user configuration.</summary>
internal static class CodexSharedSettings
{
    /// <summary>The Codex approval key.</summary>
    private const string ApprovalKey = "approval_policy";

    /// <summary>The legacy Codex sandbox key.</summary>
    private const string SandboxKey = "sandbox_mode";

    /// <summary>The Codex permission profile key.</summary>
    private const string PermissionsKey = "default_permissions";

    /// <summary>The overlapping fields owned by Codex when present.</summary>
    private static readonly SharedOption[] Options =
    [
        new("model", nameof(ExtensionSettings.DefaultModel), settings => settings.DefaultModel, (settings, value) => settings.DefaultModel = value),
        new("model_reasoning_effort", nameof(ExtensionSettings.DefaultReasoningEffort), settings => settings.DefaultReasoningEffort, (settings, value) => settings.DefaultReasoningEffort = value),
        new("model_verbosity", nameof(ExtensionSettings.DefaultVerbosity), settings => settings.DefaultVerbosity, (settings, value) => settings.DefaultVerbosity = value),
        new("service_tier", nameof(ExtensionSettings.DefaultServiceTier), settings => settings.DefaultServiceTier, (settings, value) => settings.DefaultServiceTier = value),
        new(ApprovalKey, nameof(ExtensionSettings.DefaultApprovalPolicy), ReadApproval, ApplyApproval),
        new(SandboxKey, nameof(ExtensionSettings.DefaultSandboxMode), ReadSandbox, ApplySandbox)
    ];

    /// <summary>Captures editable settings for change detection without references to mutable state.</summary>
    /// <param name="settings">The current effective settings.</param>
    /// <returns>Values keyed by Codex configuration name.</returns>
    internal static Dictionary<string, string> Capture(ExtensionSettings settings) =>
        Options.ToDictionary(option => option.Key, option => option.GetValue(settings), StringComparer.Ordinal);

    /// <summary>Restores local fallbacks before a new version of the native configuration is applied.</summary>
    /// <param name="settings">The settings with the previous native overlay.</param>
    /// <param name="saved">The local fallbacks.</param>
    /// <param name="shared">The fields previously provided by Codex.</param>
    internal static void RestoreLocalDefaults(ExtensionSettings settings, ExtensionSettings saved, HashSet<string> shared)
    {
        foreach (SharedOption option in Options.Where(option => shared.Contains(option.Property)))
        {
            option.SetValue(settings, option.GetValue(saved));
        }
    }

    /// <summary>Reads overlapping options from Codex and reports which fields should be omitted from local storage.</summary>
    /// <param name="text">The user configuration.</param>
    /// <param name="settings">The extension settings to update.</param>
    /// <returns>Names of settings owned by Codex.</returns>
    internal static HashSet<string> Apply(string? text, ExtensionSettings settings)
    {
        var shared = new HashSet<string>(StringComparer.Ordinal);
        settings.UseNativeCodexPermissions = false;
        if (text is null)
        {
            return shared;
        }

        var document = Parse(text);
        settings.UseNativeCodexPermissions = OwnsPermissions(document);
        foreach (SharedOption option in Options)
        {
            ApplyOption(document, settings, option, shared);
        }

        return shared;
    }

    /// <summary>Updates only modified shared settings while retaining other Codex config content.</summary>
    /// <param name="text">The current user configuration.</param>
    /// <param name="changes">Explicit settings changes.</param>
    /// <returns>The updated syntax document text.</returns>
    internal static string Update(string text, IReadOnlyDictionary<string, string> changes)
    {
        if (changes.Count == 0)
        {
            return text;
        }

        var document = Parse(text);
        bool nativePermissions = OwnsPermissions(document);
        foreach (KeyValuePair<string, string> change in changes)
        {
            if (nativePermissions && IsPermissionKey(change.Key))
            {
                throw new InvalidOperationException("Change the active permission profile in Codex config.toml. VSCodex cannot replace it with a legacy sandbox or approval setting.");
            }

            SetValue(document, change.Key, change.Value);
        }

        return document.ToString();
    }

    /// <summary>Serializes only settings that still belong to VSCodex.</summary>
    /// <param name="settings">The effective extension settings.</param>
    /// <param name="shared">The fields already stored by Codex.</param>
    /// <returns>The extension-specific JSON document.</returns>
    internal static JObject LocalSettings(ExtensionSettings settings, IEnumerable<string> shared)
    {
        JObject document = JObject.FromObject(settings);
        foreach (string property in shared)
        {
            _ = document.Remove(property);
        }

        return document;
    }

    /// <summary>Parses the file without rewriting it or including its content in an error message.</summary>
    /// <param name="text">The config text.</param>
    /// <returns>The verified TOML syntax.</returns>
    private static DocumentSyntax Parse(string text)
    {
        DocumentSyntax document = SyntaxParser.Parse(text);
        return document.HasErrors
            ? throw new FormatException("Codex config.toml is invalid. Correct it in Codex before editing shared VSCodex settings.")
            : document;
    }

    /// <summary>Finds an exact top-level key, including its quoted TOML spelling.</summary>
    /// <param name="document">The configuration.</param>
    /// <param name="key">The canonical key.</param>
    /// <returns>The matching key and value.</returns>
    private static KeyValueSyntax? Find(DocumentSyntax document, string key) => document.KeyValues.FirstOrDefault(entry =>
        entry.Key is { DotKeys.ChildrenCount: 0 } syntax && (syntax.Key switch
        {
            BareKeySyntax bare => bare.Key?.Text,
            StringValueSyntax quoted => quoted.Value,
            _ => null
        }) == key);

    /// <summary>Checks whether the Codex policy is richer than the legacy VSCodex controls.</summary>
    /// <param name="document">The configuration.</param>
    /// <returns>Whether Codex owns the policy decisions.</returns>
    private static bool OwnsPermissions(DocumentSyntax document) =>
        Find(document, PermissionsKey) is not null || Find(document, ApprovalKey) is { Value: not StringValueSyntax };

    /// <summary>Identifies settings that conflict with a native permission profile.</summary>
    /// <param name="key">The configuration key.</param>
    /// <returns>Whether it specifies a legacy policy.</returns>
    private static bool IsPermissionKey(string key) => key is ApprovalKey or SandboxKey;

    /// <summary>Applies one shared option to the editor view.</summary>
    /// <param name="document">The configuration.</param>
    /// <param name="settings">The effective settings.</param>
    /// <param name="option">The field mapping.</param>
    /// <param name="shared">The omitted local keys.</param>
    private static void ApplyOption(DocumentSyntax document, ExtensionSettings settings, SharedOption option, HashSet<string> shared)
    {
        KeyValueSyntax? entry = Find(document, option.Key);
        if (entry is not null || (settings.UseNativeCodexPermissions && IsPermissionKey(option.Key)))
        {
            _ = shared.Add(option.Property);
        }

        if (entry?.Value is not StringValueSyntax { Value: { } value })
        {
            return;
        }

        option.SetValue(settings, value);
    }

    /// <summary>Replaces a scalar value while preserving existing key spelling and comments.</summary>
    /// <param name="document">The configuration.</param>
    /// <param name="key">The key to update.</param>
    /// <param name="value">The new value.</param>
    private static void SetValue(DocumentSyntax document, string key, string value)
    {
        var replacement = new StringValueSyntax(value);
        if (Find(document, key) is not { } existing)
        {
            if (document.KeyValues.LastOrDefault() is { EndOfLineToken.TokenKind: TokenKind.Eof } last)
            {
                last.EndOfLineToken = SyntaxFactory.NewLine();
            }

            document.KeyValues.Add(new(key, replacement));
            return;
        }

        if (existing.Value is StringValueSyntax old)
        {
            if (old.Value == value)
            {
                return;
            }

            CopyTokenTrivia(old.Token, replacement.Token);
        }

        replacement.LeadingTrivia = existing.Value?.LeadingTrivia;
        replacement.TrailingTrivia = existing.Value?.TrailingTrivia;
        existing.Value = replacement;
    }

    /// <summary>Preserves comments attached to a token by the TOML parser.</summary>
    /// <param name="previous">The token from the existing entry.</param>
    /// <param name="replacement">The token for the new value.</param>
    private static void CopyTokenTrivia(SyntaxToken? previous, SyntaxToken? replacement)
    {
        if (previous is null || replacement is null)
        {
            return;
        }

        replacement.LeadingTrivia = previous.LeadingTrivia;
        replacement.TrailingTrivia = previous.TrailingTrivia;
    }

    /// <summary>Maps the saved approval choice without changing legacy values during unrelated edits.</summary>
    /// <param name="settings">The effective settings.</param>
    /// <returns>The native approval string.</returns>
    private static string ReadApproval(ExtensionSettings settings) => settings.DefaultApprovalPolicy switch
    {
        ApprovalPolicy.Never => "never",
        ApprovalPolicy.Untrusted => "untrusted",
        ApprovalPolicy.OnFailure => "on-failure",
        _ => "on-request"
    };

    /// <summary>Applies a Codex approval setting to the editor.</summary>
    /// <param name="settings">The effective settings.</param>
    /// <param name="value">The native approval string.</param>
    private static void ApplyApproval(ExtensionSettings settings, string value) => settings.DefaultApprovalPolicy = value switch
    {
        "never" => ApprovalPolicy.Never,
        "untrusted" => ApprovalPolicy.Untrusted,
        "on-failure" => ApprovalPolicy.OnFailure,
        _ => ApprovalPolicy.OnRequest
    };

    /// <summary>Serializes the legacy sandbox option for Codex.</summary>
    /// <param name="settings">The effective settings.</param>
    /// <returns>The native sandbox string.</returns>
    private static string ReadSandbox(ExtensionSettings settings) => settings.DefaultSandboxMode switch
    {
        SandboxMode.ReadOnly => "read-only",
        SandboxMode.DangerFullAccess => "danger-full-access",
        _ => "workspace-write"
    };

    /// <summary>Applies a Codex sandbox setting to the editor.</summary>
    /// <param name="settings">The effective settings.</param>
    /// <param name="value">The native sandbox string.</param>
    private static void ApplySandbox(ExtensionSettings settings, string value) => settings.DefaultSandboxMode = value switch
    {
        "danger-full-access" => SandboxMode.DangerFullAccess,
        "workspace-write" => SandboxMode.WorkspaceWrite,
        _ => SandboxMode.ReadOnly
    };

    /// <summary>Specifies the wire and persistence names for a shared option.</summary>
    /// <param name="key">The TOML key.</param>
    /// <param name="property">The JSON key previously used by VSCodex.</param>
    /// <param name="getValue">Reads the value.</param>
    /// <param name="setValue">Applies the value.</param>
    private sealed class SharedOption(string key, string property, Func<ExtensionSettings, string> getValue, Action<ExtensionSettings, string> setValue)
    {
        /// <summary>Gets the canonical Codex setting name.</summary>
        internal string Key { get; } = key;

        /// <summary>Gets the corresponding extension setting name.</summary>
        internal string Property { get; } = property;

        /// <summary>Gets the accessor for the option value.</summary>
        internal Func<ExtensionSettings, string> GetValue { get; } = getValue;

        /// <summary>Gets the mutator for the option value.</summary>
        internal Action<ExtensionSettings, string> SetValue { get; } = setValue;
    }
}
