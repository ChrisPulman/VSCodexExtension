// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace VSCodex.Core.Context;

/// <summary>Reads a bounded preview for an already resolved workspace reference.</summary>
public static class WorkspaceFilePreview
{
    /// <summary>Prefers an available editor buffer, falling back to the saved file.</summary>
    /// <param name="path">The path approved by workspace reference resolution.</param>
    /// <param name="maxChars">The maximum number of characters to read.</param>
    /// <param name="readBuffer">Reads only the requested document; null means unavailable.</param>
    /// <returns>A bounded snapshot, or an empty string when no content can be read.</returns>
    public static string Read(string path, int maxChars, Func<string, int, string?> readBuffer)
    {
        if (maxChars <= 0)
        {
            return string.Empty;
        }

        try
        {
            var text = readBuffer(path, maxChars);
            if (text is not null)
            {
                return text.Length > maxChars ? text.Substring(0, maxChars) : text;
            }
        }
        catch (Exception exception) when (exception is COMException or InvalidComObjectException or IOException or InvalidOperationException or ArgumentException)
        {
            // A closing or unavailable editor must not prevent the disk fallback.
        }

        return ReadSavedFile(path, maxChars);
    }

    /// <summary>Reads the saved version when the editor cannot supply a snapshot.</summary>
    /// <param name="path">The resolved document path.</param>
    /// <param name="maxChars">The maximum preview length.</param>
    /// <returns>The bounded saved content or an empty string.</returns>
    private static string ReadSavedFile(string path, int maxChars)
    {
        try
        {
            using var reader = new StreamReader(path);
            var buffer = new char[maxChars];
            var count = reader.Read(buffer, 0, buffer.Length);
            return new(buffer, 0, count);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return string.Empty;
        }
    }
}
