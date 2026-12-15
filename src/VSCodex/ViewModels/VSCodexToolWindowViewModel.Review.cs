// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VSCodex.ViewModels;

/// <summary>Runs explicit Codex code reviews from the composer.</summary>
public sealed partial class VSCodexToolWindowViewModel
{
    /// <summary>Starts a review on the current thread when the App Server is ready.</summary>
    /// <param name="submitted">The text submitted in the composer.</param>
    /// <returns>Whether the input was a review command.</returns>
    private async Task<bool> TryHandleReviewCommandAsync(string submitted)
    {
        if (!CodexReviewTarget.TryParse(submitted, out CodexReviewTarget? target))
        {
            return false;
        }

        if (target is null)
        {
            Status = CodexReviewTarget.Usage;
            return true;
        }

        if (IsRunning || Transport == CodexTransportKind.CliFallback)
        {
            Status = IsRunning
                ? "Finish the current turn before starting a review."
                : "Switch to Codex App Server to run /review.";
            return true;
        }

        if (!ValidateApprovalPolicy() || !await EnsureCodexSdkReadyForRunAsync())
        {
            return true;
        }

        await _joinableTaskFactory.SwitchToMainThreadAsync(_lifetime.Token);
        Refresh();
        if (!EnsureWorkspaceReadyForRun() || !string.Equals(Prompt, submitted, StringComparison.Ordinal))
        {
            return true;
        }

        Prompt = string.Empty;
        EnqueuePrompt(submitted, target);
        return true;
    }
}
