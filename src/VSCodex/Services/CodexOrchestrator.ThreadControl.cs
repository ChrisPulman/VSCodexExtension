// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System;
using System.Threading.Tasks;

namespace VSCodex.Services;

/// <summary>Routes user thread mutations exclusively through app-server.</summary>
public sealed partial class CodexOrchestrator : IThreadControlClient
{
    /// <summary>Gets the active transport's explicit thread controls.</summary>
    private IThreadControlClient ThreadControls => !_isCliActive && _sdk is IThreadControlClient controls
        ? controls
        : throw new NotSupportedException("Thread rename and compaction require the Codex app-server transport; CLI fallback does not support these actions.");

    /// <inheritdoc />
    public Task RenameThreadAsync(string threadId, string name) => ThreadControls.RenameThreadAsync(threadId, name);

    /// <inheritdoc />
    public Task CompactThreadAsync(string threadId) => ThreadControls.CompactThreadAsync(threadId);
}
