// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using VSCodex.Models;

namespace VSCodex.Services;

/// <summary>Converts image attachments to the bridge's JSON format.</summary>
internal static class CodexBridgeAttachments
{
    /// <summary>Creates the local image inputs for a Codex turn.</summary>
    /// <param name="attachments">The attachments included with the turn.</param>
    /// <returns>The images in submission order.</returns>
    internal static JArray CreateImageInputs(IEnumerable<CodexAttachment> attachments)
    {
        JArray images = new();
        foreach (CodexAttachment attachment in attachments)
        {
            if (string.Equals(attachment.Kind, "image", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(attachment.Path))
            {
                images.Add(new JObject { ["kind"] = "image", ["path"] = attachment.Path });
            }
        }

        return images;
    }
}
