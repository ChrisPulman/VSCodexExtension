// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System;
using System.Diagnostics;
using System.IO;

namespace VSCodex.Services;

/// <summary>Opens the Windows command shell in an explicitly resolved workspace.</summary>
internal static class WorkspaceTerminalService
{
    /// <summary>Opens a terminal, rejecting missing or stale workspace directories.</summary>
    /// <param name="workspaceRoot">The current workspace directory.</param>
    internal static void Open(string workspaceRoot)
    {
        if (string.IsNullOrWhiteSpace(workspaceRoot) || !Directory.Exists(workspaceRoot))
        {
            throw new InvalidOperationException("Open a solution or folder with an existing workspace before opening a workspace terminal.");
        }

        // A separate console works on VS 2022 without depending on private terminal APIs.
        // Pass the directory through ProcessStartInfo, never through shell command text.
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"),
            Arguments = "/d",
            WorkingDirectory = Path.GetFullPath(workspaceRoot),
            UseShellExecute = true,
        });
    }
}
