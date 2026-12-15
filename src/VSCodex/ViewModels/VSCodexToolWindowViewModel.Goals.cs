// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VSCodex.ViewModels;

/// <summary>Handles explicit goal commands independently from prompt execution.</summary>
public sealed partial class VSCodexToolWindowViewModel
{
    /// <summary>Names the status goal action and response member.</summary>
    private const string GoalStatus = "status";

    /// <summary>Formats goal state without changing it.</summary>
    /// <param name="action">The user action.</param>
    /// <param name="response">The server response.</param>
    /// <returns>The status display.</returns>
    private static string FormatGoalResponse(string action, JObject response)
    {
        if (action == "clear")
        {
            return response.Value<bool>("cleared") ? "Thread goal cleared" : "No thread goal set";
        }

        JObject? goal = response["goal"] as JObject;
        return goal is null
            ? "No thread goal set"
            : $"Goal ({goal.Value<string>(GoalStatus)}): {goal.Value<string>("objective")} — {goal.Value<long>("tokensUsed")} tokens, {goal.Value<long>("timeUsedSeconds")} seconds";
    }

    /// <summary>Handles local composer actions before validating a new turn.</summary>
    /// <returns>Whether prompt execution should stop.</returns>
    private async Task<bool> HandleComposerControlAsync() =>
        await TryHandleCompactCommandAsync(Prompt) || await TryHandleGoalCommandAsync(Prompt) ||
        await TryHandleReviewCommandAsync(Prompt) || TryHandleLocalSlashCommand(Prompt) || !ValidateApprovalPolicy();

    /// <summary>Consumes a user goal command without sending it to the model.</summary>
    /// <param name="value">The submitted composer text.</param>
    /// <returns>Whether this was a goal command.</returns>
    private async Task<bool> TryHandleGoalCommandAsync(string? value)
    {
        string text = (value ?? string.Empty).Trim();
        string name = text.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        if (!string.Equals(name, "/goal", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string argument = text.Substring(name.Length).Trim();
        string action = argument.ToLowerInvariant();
        if (argument.Length == 0)
        {
            action = GoalStatus;
        }
        else if (action is not (GoalStatus or "pause" or "resume" or "clear"))
        {
            action = "set";
        }

        await ExecuteUserGoalAsync(action, argument, value);
        return true;
    }

    /// <summary>Executes one explicitly submitted command on the captured active thread.</summary>
    /// <param name="action">The protocol action.</param>
    /// <param name="argument">The submitted objective.</param>
    /// <param name="submittedText">The composer text when the command was submitted.</param>
    /// <returns>The asynchronous operation.</returns>
    private async Task ExecuteUserGoalAsync(string action, string argument, string? submittedText)
    {
        string? threadId = _session.ThreadId;
        try
        {
            if (Transport == CodexTransportKind.CliFallback || _codex is not IThreadGoalClient goals)
            {
                throw new NotSupportedException("Thread goals require the Codex app-server transport; CLI fallback does not support goals.");
            }

            if (string.IsNullOrWhiteSpace(threadId))
            {
                throw new InvalidOperationException("Start a conversation before using /goal.");
            }

            JObject response = await goals.ExecuteGoalActionAsync(threadId!, action, action == "set" ? argument : null);
            if (!string.Equals(_session.ThreadId, threadId, StringComparison.Ordinal))
            {
                return;
            }

            Status = FormatGoalResponse(action, response);
            ClearSubmittedGoalText(submittedText);
        }
        catch (Exception exception)
        {
            Status = $"Could not {action} thread goal: {exception.Message}";
        }
    }

    /// <summary>Clears the command while preserving any draft typed during the request.</summary>
    /// <param name="submittedText">The composer text when the command was submitted.</param>
    private void ClearSubmittedGoalText(string? submittedText)
    {
        if (!string.Equals(Prompt, submittedText, StringComparison.Ordinal))
        {
            return;
        }

        Prompt = string.Empty;
    }
}
