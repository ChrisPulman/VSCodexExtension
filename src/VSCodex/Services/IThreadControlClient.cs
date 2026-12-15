// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Threading.Tasks;

namespace VSCodex.Services;

/// <summary>Supports explicit user changes to an existing server thread.</summary>
public interface IThreadControlClient
{
    /// <summary>Sets the user-facing name of the exact supplied thread.</summary>
    /// <param name="threadId">The server thread identifier.</param>
    /// <param name="name">The requested name.</param>
    /// <returns>The asynchronous operation.</returns>
    Task RenameThreadAsync(string threadId, string name);

    /// <summary>Requests compaction; completion arrives in server notifications.</summary>
    /// <param name="threadId">The server thread identifier.</param>
    /// <returns>The asynchronous operation.</returns>
    Task CompactThreadAsync(string threadId);
}
