// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VSCodex.ViewModels;

/// <summary>Handles explicit manual compaction without creating a prompt turn.</summary>
public sealed partial class VSCodexToolWindowViewModel
{
    /// <summary>Submits compaction against the thread captured at invocation.</summary>
    /// <param name="value">The submitted composer text.</param>
    /// <returns>Whether the command was consumed.</returns>
    private async Task<bool> TryHandleCompactCommandAsync(string? value)
    {
        string text = (value ?? string.Empty).Trim();
        string name = text.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        if (!string.Equals(name, "/compact", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string sessionId = _session.Id;
        string? threadId = _session.ThreadId;
        try
        {
            IThreadControlClient controls = ValidateCompactionRequest(text, name, threadId);
            await controls.CompactThreadAsync(threadId!);
            if (string.Equals(_session.Id, sessionId, StringComparison.Ordinal) && string.Equals(_session.ThreadId, threadId, StringComparison.Ordinal))
            {
                Status = "Compaction requested for the current thread";
                ClearSubmittedGoalText(value);
            }
        }
        catch (Exception exception)
        {
            if (string.Equals(_session.Id, sessionId, StringComparison.Ordinal))
            {
                Status = $"Could not compact thread: {exception.Message}";
            }
        }

        return true;
    }

    /// <summary>Validates a manual control without creating a thread.</summary>
    /// <param name="text">The full command.</param>
    /// <param name="name">The command name.</param>
    /// <param name="threadId">The captured target thread.</param>
    /// <returns>The supported transport.</returns>
    private IThreadControlClient ValidateCompactionRequest(string text, string name, string? threadId)
    {
        if (!string.Equals(text, name, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Use /compact without arguments.");
        }

        if (IsRunning)
        {
            throw new InvalidOperationException("Wait for the active turn to finish before compacting.");
        }

        if (string.IsNullOrWhiteSpace(threadId))
        {
            throw new InvalidOperationException("Start a conversation before using /compact.");
        }

        return Transport != CodexTransportKind.CliFallback && _codex is IThreadControlClient controls
            ? controls
            : throw new NotSupportedException("Manual compaction requires the Codex app-server transport.");
    }
}
