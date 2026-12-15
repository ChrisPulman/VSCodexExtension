// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace VSCodex.Services;

/// <summary>Forwards explicit thread controls once without turn fallback.</summary>
public sealed partial class CodexSdkJsonClient : IThreadControlClient
{
    /// <inheritdoc />
    public Task RenameThreadAsync(string threadId, string name) => SendThreadControlAsync(threadId, "rename", name);

    /// <inheritdoc />
    public Task CompactThreadAsync(string threadId) => SendThreadControlAsync(threadId, "compact", null);

    /// <summary>Sends a user action without replaying a failed mutation.</summary>
    /// <param name="threadId">The captured target.</param>
    /// <param name="action">The requested action.</param>
    /// <param name="name">The optional new name.</param>
    /// <returns>The asynchronous operation.</returns>
    private async Task SendThreadControlAsync(string threadId, string action, string? name)
    {
        await EnsureBridgeAsync().ConfigureAwait(false);
        await SendAsync(new JObject
        {
            [CommandPropertyName] = "threadControl",
            [ThreadIdPropertyName] = threadId,
            [nameof(action)] = action,
            [nameof(name)] = name,
            ["origin"] = "user"
        }).ConfigureAwait(false);
    }
}
