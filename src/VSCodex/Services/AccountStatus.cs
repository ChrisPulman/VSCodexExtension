// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using Newtonsoft.Json.Linq;

namespace VSCodex.Services;

/// <summary>Projects public account metadata without rendering credential fields or raw responses.</summary>
internal static class AccountStatus
{
    /// <summary>Formats supported account states using a bounded set of display labels.</summary>
    /// <param name="response">The account/read result.</param>
    /// <returns>A safe native display label.</returns>
    internal static string Format(JObject response)
    {
        JObject result = response["result"] as JObject ?? response;
        return result["account"] is JObject metadata ? metadata.Value<string>("type") switch
        {
            "apiKey" => "Signed in with an API key",
            "chatgpt" => "Signed in with ChatGPT",
            "chatgptAuthTokens" => "Signed in with externally managed ChatGPT credentials",
            "amazonBedrock" => "Amazon Bedrock credentials configured",
            _ => "Account configured (unrecognized authentication type)"
        } : result.Value<bool?>("requiresOpenaiAuth") switch
        {
            true => "Signed out — sign in with the Codex CLI",
            false => "Provider does not require OpenAI sign-in",
            _ => "Account status unavailable"
        };
    }
}
