// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace VSCodex.ViewModels;

/// <summary>Displays Codex account state and runs explicit sign-in actions.</summary>
public sealed partial class VSCodexToolWindowViewModel
{
    /// <summary>Stores the browser sign in command.</summary>
    private ReactiveCommand<Unit, Unit>? _signInAccountCommand;

    /// <summary>Stores the cancellation command.</summary>
    private ReactiveCommand<Unit, Unit>? _cancelAccountSignInCommand;

    /// <summary>Stores the current account display text.</summary>
    private string _accountStatusText = "Account status has not been checked";

    /// <summary>Stores the lazily created refresh command.</summary>
    private ReactiveCommand<Unit, Unit>? _refreshAccountStatusCommand;

    /// <summary>Gets the user initiated browser sign in command.</summary>
    public ReactiveCommand<Unit, Unit> SignInAccountCommand => _signInAccountCommand ??=
        ReactiveCommand.CreateFromTask(SignInAccountAsync, outputScheduler: _uiScheduler);

    /// <summary>Gets the pending sign in cancellation command.</summary>
    public ReactiveCommand<Unit, Unit> CancelAccountSignInCommand => _cancelAccountSignInCommand ??=
        ReactiveCommand.CreateFromTask(CancelAccountSignInAsync, outputScheduler: _uiScheduler);

    /// <summary>Gets the user-initiated account refresh command.</summary>
    public ReactiveCommand<Unit, Unit> RefreshAccountStatusCommand => _refreshAccountStatusCommand ??=
        ReactiveCommand.CreateFromTask(RefreshAccountStatusAsync, outputScheduler: _uiScheduler);

    /// <summary>Gets the account state without credential or personal fields.</summary>
    public string AccountStatusText
    {
        get => _accountStatusText;
        private set => this.RaiseAndSetIfChanged(ref _accountStatusText, value);
    }

    /// <summary>Opens the app server authorization URL in the default browser.</summary>
    /// <returns>A task that completes after opening the browser.</returns>
    private async Task SignInAccountAsync()
    {
        try
        {
            if (_codex is not IAccountLoginClient client)
            {
                return;
            }

            var response = await client.StartAccountLoginAsync().ConfigureAwait(false);
            var result = response["result"] as JObject ?? response;
            var address = result.Value<string>("authUrl");
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)
                || uri.Scheme != "https" || uri.Host != "auth.openai.com" || !uri.IsDefaultPort || !string.IsNullOrEmpty(uri.UserInfo))
            {
                await client.CancelAccountLoginAsync().ConfigureAwait(false);
                throw new InvalidOperationException("Unsupported sign in URL.");
            }

            using var browser = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            await _joinableTaskFactory.SwitchToMainThreadAsync(_lifetime.Token);
            AccountStatusText = "Complete sign in in your browser, then refresh account status";
        }
        catch (Exception)
        {
            await _joinableTaskFactory.SwitchToMainThreadAsync(_lifetime.Token);
            AccountStatusText = "Browser sign in could not start. Cancel sign in before retrying.";
        }
    }

    /// <summary>Cancels browser authorization without signing out the current account.</summary>
    /// <returns>A task that completes after the account status has refreshed.</returns>
    private async Task CancelAccountSignInAsync()
    {
        try
        {
            if (_codex is IAccountLoginClient client)
            {
                await client.CancelAccountLoginAsync().ConfigureAwait(false);
            }

            await RefreshAccountStatusAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            await _joinableTaskFactory.SwitchToMainThreadAsync(_lifetime.Token);
            AccountStatusText = "Sign in cancellation unavailable. Refresh account status and try again.";
        }
    }

    /// <summary>Reads status without changing sign-in state or requesting token refresh.</summary>
    /// <returns>A task that completes after the display is updated.</returns>
    private async Task RefreshAccountStatusAsync()
    {
        string status;
        try
        {
            status = _codex is IAccountStatusClient accountClient
                ? await accountClient.ReadAccountStatusAsync().ConfigureAwait(false)
                : "Account status requires the Codex app-server transport";
        }
        catch (Exception)
        {
            // Authentication errors may contain sensitive provider details; do not display them.
            status = "Account status unavailable — check Codex CLI sign-in and try again";
        }

        await _joinableTaskFactory.SwitchToMainThreadAsync(_lifetime.Token);
        AccountStatusText = status;
    }

    /// <summary>Routes sanitized account events without modifying the conversation status.</summary>
    /// <param name="type">The event type.</param>
    /// <returns>Whether the event was handled.</returns>
    private bool HandleAccountEvent(string type)
    {
        if (type == "account-status-changed")
        {
            TaskObserver.FireAndForget(RefreshAccountStatusAsync());
            return true;
        }

        if (type != "account-login-failed")
        {
            return false;
        }

        AccountStatusText = "Codex sign-in did not complete";
        return true;
    }
}
