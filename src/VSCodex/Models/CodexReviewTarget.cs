// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System;
using Newtonsoft.Json.Linq;

namespace VSCodex.Models;

/// <summary>Parses an explicit review command into an App Server review target.</summary>
/// <param name="kind">The App Server target type.</param>
/// <param name="value">The target details.</param>
internal sealed class CodexReviewTarget(string kind, string? value)
{
    /// <summary>The supported review syntax displayed beside an invalid command.</summary>
    internal const string Usage = "Use /review, /review base <branch>, /review commit <revision>, or /review custom <instructions>.";

    /// <summary>The command token, target token, and remaining argument.</summary>
    private const int CommandPartCount = 3;

    /// <summary>Gets the App Server target type.</summary>
    internal string Kind { get; } = kind;

    /// <summary>Recognizes review commands and returns their protocol payload.</summary>
    /// <param name="text">The composer input.</param>
    /// <param name="target">The target, or null when usage should be shown.</param>
    /// <returns>Whether this input is a review command.</returns>
    internal static bool TryParse(string? text, out CodexReviewTarget? target)
    {
        target = null;
        string[] parts = (text ?? string.Empty).Trim().Split([' ', '\t', '\r', '\n'], CommandPartCount, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !string.Equals(parts[0], "/review", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (parts.Length == 1)
        {
            target = new("uncommittedChanges", null);
            return true;
        }

        if (parts.Length != CommandPartCount)
        {
            return true;
        }

        string argument = parts[2].Trim();
        target = parts[1].ToLowerInvariant() switch
        {
            "base" => new("baseBranch", argument),
            "commit" => new("commit", argument),
            "custom" => new("custom", argument),
            _ => null
        };
        return true;
    }

    /// <summary>Creates the wire payload for one review request.</summary>
    /// <returns>The typed App Server target.</returns>
    internal JObject ToPayload()
    {
        JObject target = new() { ["type"] = Kind };
        string? key = Kind switch
        {
            "baseBranch" => "branch",
            "commit" => "sha",
            "custom" => "instructions",
            _ => null
        };
        if (key is not null)
        {
            target[key] = value;
        }

        return target;
    }
}
