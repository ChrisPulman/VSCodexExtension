// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using VSCodex.Core.Context;

namespace VSCodex.Tests;

/// <summary>Checks bounded editor snapshots and saved-file fallback.</summary>
public sealed class WorkspaceFilePreviewTests
{
    /// <summary>The editor text fixture.</summary>
    private const string UnsavedText = "unsaved";

    /// <summary>The bounded editor length.</summary>
    private const int UnsavedLength = 7;

    /// <summary>The bounded disk length.</summary>
    private const int SavedLength = 5;

    /// <summary>The full preview limit.</summary>
    private const int PreviewLength = 100;

    /// <summary>Explicit references snapshot only the requested buffer within its limit.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Read_UnsavedBuffer_PrefersCurrentTextAndRequestsOnlyResolvedPath()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "saved");
            string? requestedPath = null;
            var requestedLimit = 0;
            var result = WorkspaceFilePreview.Read(path, UnsavedLength, (requested, limit) =>
            {
                requestedPath = requested;
                requestedLimit = limit;
                return "unsaved content";
            });
            await Assert.That(result).IsEqualTo(UnsavedText);
            await Assert.That(requestedPath).IsEqualTo(path);
            await Assert.That(requestedLimit).IsEqualTo(UnsavedLength);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>An empty editor buffer takes precedence over stale saved content.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Read_EmptyEditorBuffer_PreservesUnsavedDeletion()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "saved content");
            await Assert.That(WorkspaceFilePreview.Read(path, PreviewLength, (_, _) => string.Empty)).IsEqualTo(string.Empty);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Unavailable editors fall back to bounded saved content.</summary>
    /// <param name="editorThrows">Whether the editor fails while reading.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Read_UnavailableEditor_FallsBackToBoundedDiskText(bool editorThrows)
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "saved content");
            var result = WorkspaceFilePreview.Read(path, SavedLength, (_, _) => editorThrows ? throw new IOException("closed") : null);
            await Assert.That(result).IsEqualTo("saved");
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>A disabled preview never requests editor content.</summary>
    /// <param name="limit">The nonpositive preview limit.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    public async Task Read_NonPositiveLimit_DoesNotCaptureBuffer(int limit)
    {
        var called = false;
        var result = WorkspaceFilePreview.Read("missing.cs", limit, (_, _) =>
        {
            called = true;
            return "content";
        });
        await Assert.That(result).IsEqualTo(string.Empty);
        await Assert.That(called).IsFalse();
    }

    /// <summary>Missing saved content still permits an available editor snapshot.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Read_MissingSavedFile_UsesBufferOrReturnsEmpty()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.cs");
        await Assert.That(WorkspaceFilePreview.Read(path, PreviewLength, (_, _) => UnsavedText)).IsEqualTo(UnsavedText);
        await Assert.That(WorkspaceFilePreview.Read(path, PreviewLength, (_, _) => null)).IsEqualTo(string.Empty);
    }
}
