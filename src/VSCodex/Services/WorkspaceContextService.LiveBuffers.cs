// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System;
using System.IO;
using EnvDTE;
using Microsoft.VisualStudio.Shell;
using VSCodex.Core.Context;

namespace VSCodex.Services;

/// <summary>Supplies current editor text for explicit workspace references.</summary>
public sealed partial class WorkspaceContextService
{
    /// <summary>Snapshots an explicitly referenced file without opening or saving documents.</summary>
    /// <param name="path">The resolved document path.</param>
    /// <param name="maxChars">The maximum preview length.</param>
    /// <returns>The bounded document snapshot.</returns>
    private string ReadReferencedFilePreview(string path, int maxChars)
        => WorkspaceFilePreview.Read(path, maxChars, ReadOpenDocumentBuffer);

    /// <summary>Reads only the matching open document when Visual Studio's UI thread is available.</summary>
    /// <param name="path">The resolved document path.</param>
    /// <param name="maxChars">The maximum preview length.</param>
    /// <returns>The editor text, or null when unavailable.</returns>
    private string? ReadOpenDocumentBuffer(string path, int maxChars)
    {
        if (!ThreadHelper.CheckAccess())
        {
            return null;
        }

        ThreadHelper.ThrowIfNotOnUIThread();
        var documents = (_serviceProvider.GetService(typeof(DTE)) as DTE)?.Documents;
        if (documents is null)
        {
            return null;
        }

        var fullPath = Path.GetFullPath(path);
        foreach (Document document in documents)
        {
            if (string.IsNullOrWhiteSpace(document.FullName)
                || !string.Equals(Path.GetFullPath(document.FullName), fullPath, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (document.Object("TextDocument") is not TextDocument textDocument)
            {
                return null;
            }

            var start = textDocument.StartPoint.CreateEditPoint();
            var end = textDocument.StartPoint.CreateEditPoint();
            end.CharRight(Math.Min(maxChars, Math.Max(0, textDocument.EndPoint.AbsoluteCharOffset - 1)));
            return start.GetText(end);
        }

        return null;
    }
}
