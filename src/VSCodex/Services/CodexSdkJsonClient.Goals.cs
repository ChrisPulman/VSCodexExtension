// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace VSCodex.Services;

/// <summary>Forwards goal actions without creating a turn or retrying mutations.</summary>
public sealed partial class CodexSdkJsonClient
{
    /// <inheritdoc />
    public async Task<JObject> ExecuteGoalActionAsync(string threadId, string action, string? objective)
    {
        await EnsureBridgeAsync().ConfigureAwait(false);
        return await SendAsync(new JObject
        {
            [CommandPropertyName] = "threadGoal",
            [ThreadIdPropertyName] = threadId,
            [nameof(action)] = action,
            [nameof(objective)] = objective,
            ["origin"] = "user"
        }).ConfigureAwait(false);
    }
}
