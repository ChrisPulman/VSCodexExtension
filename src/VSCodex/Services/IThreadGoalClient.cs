// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace VSCodex.Services;

/// <summary>Exposes explicit user goal actions on one existing thread.</summary>
public interface IThreadGoalClient
{
    /// <summary>Reads or changes a thread goal following an explicit user action.</summary>
    /// <param name="threadId">The exact active thread.</param>
    /// <param name="action">Status, pause, resume, clear, or set.</param>
    /// <param name="objective">The objective for set.</param>
    /// <returns>The server response.</returns>
    Task<JObject> ExecuteGoalActionAsync(string threadId, string action, string? objective);
}
