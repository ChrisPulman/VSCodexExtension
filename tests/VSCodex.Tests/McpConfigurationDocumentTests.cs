// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using Newtonsoft.Json.Linq;
using Tomlyn;
using Tomlyn.Model;
using VSCodex.Services;

namespace VSCodex.Tests;

/// <summary>Verifies portable MCP import and preservation of canonical Codex configuration.</summary>
public sealed class McpConfigurationDocumentTests
{
    /// <summary>The preserved startup timeout.</summary>
    private const long StartupTimeout = 45L;

    /// <summary>The portable server collection key.</summary>
    private const string ServersKey = "mcpServers";

    /// <summary>The test environment variable name.</summary>
    private const string TokenVariable = "TOKEN";

    /// <summary>The common stdio JSON shape produces canonical Codex tables.</summary>
    /// <returns>The asynchronous assertion operation.</returns>
    [Test]
    public async Task ImportsStandardMcpServersJson()
    {
        var servers = McpConfigurationDocument.Import("""{"mcpServers":{"uiinspect-mcp":{"type":"stdio","command":"dnx","args":["UIInspect.MCP.Server@1.2.0","--yes"]}}}""");
        string text = McpConfigurationDocument.Merge(string.Empty, servers);
        var reloaded = McpConfigurationDocument.Read(text);
        await Assert.That(reloaded.Count).IsEqualTo(1);
        await Assert.That(reloaded[0].Name).IsEqualTo("uiinspect-mcp");
        await Assert.That(reloaded[0].Command).IsEqualTo("dnx");
        await Assert.That(reloaded[0].Args[0]).IsEqualTo("UIInspect.MCP.Server@1.2.0");
        await Assert.That(text.Contains("mcp_servers")).IsTrue();
        await Assert.That(text.Contains(ServersKey)).IsFalse();
    }

    /// <summary>Editing a command retains nested server metadata and unrelated project trust.</summary>
    /// <returns>The asynchronous assertion operation.</returns>
    [Test]
    public async Task PreservesAdvancedServerFieldsAndProjectTrust()
    {
        const string original = """
            model = "example-model"
            [projects.'C:\\work']
            trust_level = "trusted"
            [mcp_servers.'quoted.server']
            command = "old"
            args = ["a\\b", "quote\"value"]
            startup_timeout_sec = 45
            env_vars = ["TOKEN"]
            [mcp_servers.'quoted.server'.env]
            TOKEN = "${TOKEN}"
            [mcp_servers.'quoted.server'.http_headers]
            Example = "preserved"
            """;
        var servers = McpConfigurationDocument.Read(original);
        servers[0].Command = "dnx";
        string text = McpConfigurationDocument.Merge(original, servers);
        TomlTable root = TomlSerializer.Deserialize<TomlTable>(text)!;
        TomlTable entries = (TomlTable)root["mcp_servers"];
        TomlTable server = (TomlTable)entries["quoted.server"];
        await Assert.That(root["model"]).IsEqualTo("example-model");
        await Assert.That(root.ContainsKey("projects")).IsTrue();
        await Assert.That(server["startup_timeout_sec"]).IsEqualTo(StartupTimeout);
        await Assert.That(((TomlTable)server["env"])[TokenVariable]).IsEqualTo("${TOKEN}");
        await Assert.That(((TomlTable)server["http_headers"])["Example"]).IsEqualTo("preserved");
        await Assert.That(McpConfigurationDocument.Read(text)[0].Args[1]).IsEqualTo("quote\"value");
        JObject exported = JObject.Parse(McpConfigurationDocument.Export(servers));
        await Assert.That((string?)exported[ServersKey]?["quoted.server"]?["type"]).IsEqualTo("stdio");
    }

    /// <summary>URL imports preserve credentials as environment variable references.</summary>
    /// <returns>The asynchronous assertion operation.</returns>
    [Test]
    public async Task PreservesRemoteEnvironmentReferences()
    {
        const string json = """
            {"mcpServers":{"remote":{"type":"http","url":"https://example.com/mcp","bearer_token_env_var":"TOKEN","env":{"TOKEN":"${TOKEN}"}}}}
            """;
        var servers = McpConfigurationDocument.Import(json);
        string result = McpConfigurationDocument.Export(McpConfigurationDocument.Read(McpConfigurationDocument.Merge(string.Empty, servers)));
        JObject server = (JObject)JObject.Parse(result)[ServersKey]!["remote"]!;
        await Assert.That((string?)server["url"]).IsEqualTo("https://example.com/mcp");
        await Assert.That((string?)server["bearer_token_env_var"]).IsEqualTo(TokenVariable);
        await Assert.That((string?)server["env"]?[TokenVariable]).IsEqualTo("${TOKEN}");
    }
}
