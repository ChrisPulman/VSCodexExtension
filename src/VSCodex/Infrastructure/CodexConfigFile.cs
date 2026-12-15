// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System;
using System.IO;

namespace VSCodex.Infrastructure;

/// <summary>Applies scoped edits to the settings shared with Codex.</summary>
internal static class CodexConfigFile
{
    /// <summary>Serializes config edits within this Visual Studio process.</summary>
    private static readonly object Sync = new();

    /// <summary>Reads the file without creating a configuration on disk.</summary>
    /// <param name="path">The Codex config file.</param>
    /// <returns>The existing content, or null if the file is absent.</returns>
    internal static string? Read(string path)
    {
        try
        {
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using StreamReader reader = new(stream);
            return reader.ReadToEnd();
        }
        catch (IOException exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Transforms the latest content and atomically replaces it if the edit changed anything.</summary>
    /// <param name="path">The Codex config file.</param>
    /// <param name="transform">A transform that preserves settings it does not own.</param>
    internal static void Update(string path, Func<string, string> transform)
    {
        lock (Sync)
        {
            string? previous = Read(path);
            string updated = transform(previous ?? string.Empty);
            if (string.Equals(previous ?? string.Empty, updated, StringComparison.Ordinal))
            {
                return;
            }

            Replace(path, previous, updated);
        }
    }

    /// <summary>Commits an edit only while the original content still matches.</summary>
    /// <param name="path">The Codex config file.</param>
    /// <param name="previous">The content used to prepare the edit.</param>
    /// <param name="updated">The new content.</param>
    private static void Replace(string path, string? previous, string updated)
    {
        path = Path.GetFullPath(path);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporary, updated);
            if (!string.Equals(Read(path), previous, StringComparison.Ordinal))
            {
                throw new IOException("Codex settings changed while VSCodex was saving them. Reload the settings and try again.");
            }

            if (previous is null)
            {
                File.Move(temporary, path);
            }
            else
            {
                File.Replace(temporary, path, null);
            }
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
