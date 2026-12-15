// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using Newtonsoft.Json.Linq;
using TUnit.Assertions.Enums;
using VSCodex.Models;
using VSCodex.Services;

namespace VSCodex.Tests;

/// <summary>Verifies the local image payload consumed by the Codex bridge.</summary>
public sealed class CodexBridgeAttachmentsTests
{
    /// <summary>The bridge kind for local images.</summary>
    private const string ImageKind = "image";

    /// <summary>Only valid image paths are sent, using the bridge's field names and the original order.</summary>
    /// <returns>A task that completes after assertions.</returns>
    [Test]
    public async Task CreateImageInputs_WithMixedAttachments_SendsImagesInOrder()
    {
        const string firstPath = @"C:\Screenshots\screen shot.png";
        const string secondPath = @"C:\Screenshots\日本語.png";
        CodexAttachment[] attachments =
        [
            new() { Kind = ImageKind, Path = firstPath },
            new() { Path = "notes.txt" },
            new() { Kind = ImageKind },
            new() { Kind = "Image", Path = secondPath }
        ];

        JArray payload = JArray.Parse(CodexBridgeAttachments.CreateImageInputs(attachments).ToString());

        await Assert.That(payload.Select(image => image.Value<string>("path") ?? string.Empty))
            .IsEquivalentTo([firstPath, secondPath], CollectionOrdering.Matching);
        await Assert.That(payload.All(image => image.Value<string>("kind") == ImageKind)).IsTrue();
    }
}
