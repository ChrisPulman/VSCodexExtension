// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System;
using VSCodex.Models;

namespace VSCodex.Services;

/// <summary>Validates approval policies against the Codex transports.</summary>
internal static class ApprovalPolicyRules
{
    /// <summary>Checks whether the saved policy can be used for a new turn.</summary>
    /// <param name="policy">The saved or selected policy.</param>
    /// <returns>Whether Codex can use the policy.</returns>
    internal static bool IsSupported(ApprovalPolicy policy) => policy is ApprovalPolicy.OnRequest or ApprovalPolicy.Never;

    /// <summary>Returns an error the user can resolve in VSCodex settings.</summary>
    /// <param name="policy">The unsupported policy.</param>
    /// <returns>The error message.</returns>
    internal static string UnsupportedMessage(ApprovalPolicy policy)
        => $"The saved approval policy ({policy}) requires an update. Choose OnRequest or Never in VSCodex settings before running.";

    /// <summary>Converts a supported policy to the CLI and App Server value.</summary>
    /// <param name="policy">The policy for the current turn.</param>
    /// <returns>The transport value.</returns>
    internal static string ToTransportValue(ApprovalPolicy policy) => policy switch
    {
        ApprovalPolicy.OnRequest => "on-request",
        ApprovalPolicy.Never => "never",
        _ => throw new InvalidOperationException(UnsupportedMessage(policy))
    };
}
