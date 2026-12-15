// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Threading.Tasks;

namespace VSCodex.Services;

/// <summary>Provides a read-only view of public app-server account state.</summary>
public interface IAccountStatusClient
{
    /// <summary>Reads account state without requesting credential refresh.</summary>
    /// <returns>The safe account display text.</returns>
    Task<string> ReadAccountStatusAsync();
}
