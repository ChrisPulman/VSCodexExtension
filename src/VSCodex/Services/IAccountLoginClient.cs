// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace VSCodex.Services;

/// <summary>Controls user initiated browser sign in through the shared Codex account.</summary>
public interface IAccountLoginClient
{
    /// <summary>Starts browser sign-in and returns the authorization URL.</summary>
    /// <returns>The sanitized response.</returns>
    Task<JObject> StartAccountLoginAsync();

    /// <summary>Cancels the active browser sign in.</summary>
    /// <returns>A task that completes after cancellation.</returns>
    Task CancelAccountLoginAsync();
}
