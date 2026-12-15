// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VSCodex.Infrastructure;
using VSCodex.Models;

namespace VSCodex.Services;

/// <summary>Shares overlapping settings with the installed Codex client.</summary>
public sealed partial class SettingsStore
{
    /// <summary>The configuration most recently applied under the settings lock.</summary>
    private static string? _codexConfigText;

    /// <summary>The overlapping settings last published to callers.</summary>
    private static Dictionary<string, string> _codexBaseline = new(StringComparer.Ordinal);

    /// <summary>The settings whose authoritative values are stored in Codex.</summary>
    private static HashSet<string> _codexOwnedProperties = new(StringComparer.Ordinal);

    /// <summary>Reads Codex settings and snapshots the effective values.</summary>
    /// <param name="settings">The local settings to overlay.</param>
    private static void ApplyCodexSettings(ExtensionSettings settings) =>
        ApplyCodexSettings(settings, CodexConfigFile.Read(LocalPaths.UserCodexConfig));

    /// <summary>Applies a specific version of the shared configuration file.</summary>
    /// <param name="settings">The local settings to overlay.</param>
    /// <param name="content">The config file text, if present.</param>
    private static void ApplyCodexSettings(ExtensionSettings settings, string? content)
    {
        try
        {
            _codexOwnedProperties = CodexSharedSettings.Apply(content, settings);
        }
        catch (FormatException)
        {
            // Leave the file intact so Codex can diagnose it. The write path reports the error.
            settings.UseNativeCodexPermissions = true;
        }

        _codexConfigText = content;
        _codexBaseline = CodexSharedSettings.Capture(settings);
    }

    /// <summary>Persists explicit edits to supported shared Codex settings.</summary>
    /// <param name="settings">The edited settings.</param>
    private static void SaveCodexSettings(ExtensionSettings settings)
    {
        string path = LocalPaths.UserCodexConfig;
        var changes = CodexSharedSettings.Capture(settings)
            .Where(entry => _codexBaseline.TryGetValue(entry.Key, out string? value) && value != entry.Value)
            .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);
        if (changes.Count > 0 && (File.Exists(path) || IsCodexInstalled(settings.CodexCliPath)))
        {
            CodexConfigFile.Update(path, text => CodexSharedSettings.Update(text, changes));
        }

        ApplyCodexSettings(settings);
    }

    /// <summary>Detects an installed Codex executable without launching it.</summary>
    /// <param name="configuredPath">The extension's Codex command.</param>
    /// <returns>Whether an executable is available.</returns>
    private static bool IsCodexInstalled(string configuredPath)
    {
        string command = CodexEnvironmentService.ResolveCodexCliPath(configuredPath);
        return File.Exists(command) || (!Path.IsPathRooted(command) &&
            (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator)
                .Where(directory => !string.IsNullOrWhiteSpace(directory))
                .Select(directory => Path.Combine(directory.Trim().Trim('"'), command))
                .Any(candidate => File.Exists(candidate) || File.Exists($"{candidate}.cmd") || File.Exists($"{candidate}.exe")));
    }

    /// <summary>Writes the local settings without keys already provided by Codex.</summary>
    /// <param name="path">The local JSON file.</param>
    /// <param name="settings">The effective settings.</param>
    private static void WriteLocalSettings(string path, ExtensionSettings settings) =>
        Store.Write(path, CodexSharedSettings.LocalSettings(settings, _codexOwnedProperties));

    /// <summary>Applies changes made by another Codex client before settings are used.</summary>
    private void RefreshCodexSettings()
    {
        string? content = CodexConfigFile.Read(LocalPaths.UserCodexConfig);
        if (string.Equals(content, _codexConfigText, StringComparison.Ordinal))
        {
            return;
        }

        ExtensionSettings current = _settings.Value;
        ExtensionSettings saved = Store.ReadOrCreate<ExtensionSettings>(LocalPaths.SettingsFile);
        CodexSharedSettings.RestoreLocalDefaults(current, saved, _codexOwnedProperties);
        ApplyCodexSettings(current, content);
        _settings.OnNext(current);
    }
}
