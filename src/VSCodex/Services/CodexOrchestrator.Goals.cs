// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace VSCodex.Services;

/// <summary>Routes goal control exclusively through the app server.</summary>
public sealed partial class CodexOrchestrator
{
    /// <inheritdoc />
    public Task<JObject> ExecuteGoalActionAsync(string threadId, string action, string? objective) =>
        !_isCliActive && _sdk is IThreadGoalClient goals
            ? goals.ExecuteGoalActionAsync(threadId, action, objective)
            : throw new NotSupportedException("Thread goals require the Codex app-server transport; CLI fallback does not support goals.");
}
