// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Tomlyn;
using Tomlyn.Model;
using VSCodex.Models;

namespace VSCodex.Services;

/// <summary>Converts MCP interchange documents and merges editable server fields into Codex TOML.</summary>
public static class McpConfigurationDocument
{
    /// <summary>The stdio executable field.</summary>
    private const string CommandKey = "command";

    /// <summary>Reads the canonical Codex configuration without changing it.</summary>
    /// <param name="text">The TOML document.</param>
    /// <returns>The configured servers.</returns>
    public static IReadOnlyList<McpServerDefinition> Read(string text)
    {
        TomlTable root = TomlSerializer.Deserialize<TomlTable>(text)!;
        return root.TryGetValue("mcp_servers", out object? value) && value is TomlTable servers
            ? servers.Where(entry => entry.Value is TomlTable).Select(entry => FromTable(entry.Key, (TomlTable)entry.Value)).ToList()
            : [];
    }

    /// <summary>Reads the common mcpServers JSON interchange shape.</summary>
    /// <param name="json">The interchange document.</param>
    /// <returns>The imported drafts.</returns>
    public static IReadOnlyList<McpServerDefinition> Import(string json)
    {
        JObject root = JObject.Parse(json);
        if (root["mcpServers"] is not JObject servers)
        {
            throw new FormatException("Expected a JSON object containing mcpServers.");
        }

        return servers.Properties().Select(entry => FromTable(entry.Name, ConvertObject(entry.Value as JObject ?? throw new FormatException("Each MCP server must be an object.")))).ToList();
    }

    /// <summary>Writes a portable JSON document, retaining advanced server fields.</summary>
    /// <param name="servers">The server drafts.</param>
    /// <returns>The interchange document.</returns>
    public static string Export(IEnumerable<McpServerDefinition> servers)
    {
        JObject result = new();
        foreach (McpServerDefinition server in servers)
        {
            JObject properties = JObject.FromObject(ToTable(server));
            properties["type"] = server.TransportType == "url" ? "http" : "stdio";
            result.Add(server.Name, properties);
        }

        return new JObject { ["mcpServers"] = result }.ToString();
    }

    /// <summary>Replaces the server collection while preserving all unrelated TOML values.</summary>
    /// <param name="text">The existing document.</param>
    /// <param name="servers">The edited servers.</param>
    /// <returns>The merged TOML document.</returns>
    public static string Merge(string text, IEnumerable<McpServerDefinition> servers)
    {
        TomlTable root = TomlSerializer.Deserialize<TomlTable>(text)!;
        TomlTable entries = new();
        foreach (McpServerDefinition server in servers)
        {
            if (string.IsNullOrWhiteSpace(server.Name))
            {
                throw new FormatException("An MCP server name is required.");
            }

            if (entries.ContainsKey(server.Name))
            {
                throw new FormatException("MCP server names must be unique.");
            }

            entries.Add(server.Name, ToTable(server));
        }

        root["mcp_servers"] = entries;
        return TomlSerializer.Serialize(root);
    }

    /// <summary>Maps a server table to an editable draft.</summary>
    /// <param name="name">The server name.</param>
    /// <param name="table">The complete server table.</param>
    /// <returns>The editable draft.</returns>
    private static McpServerDefinition FromTable(string name, TomlTable table)
    {
        McpServerDefinition server = new() { Name = name, Configuration = table };
        server.Command = GetString(table, CommandKey);
        server.Url = GetString(table, "url");
        server.TransportType = string.IsNullOrEmpty(server.Url) ? "stdio" : "url";
        server.IsEnabled = !table.TryGetValue("enabled", out object? enabled) || enabled is not false;
        if (table.TryGetValue("args", out object? args) && args is System.Collections.IEnumerable values)
        {
            server.Args.AddRange(values.Cast<object>().Select(value => value as string ?? throw new FormatException("MCP arguments must be strings.")));
        }

        if (table.TryGetValue("env", out object? env) && env is TomlTable environment)
        {
            foreach (KeyValuePair<string, object> entry in environment)
            {
                server.Env.Add(entry.Key, entry.Value as string ?? throw new FormatException("MCP environment values must be strings."));
            }
        }

        return server;
    }

    /// <summary>Overlays editable fields on the preserved server configuration.</summary>
    /// <param name="server">The editable draft.</param>
    /// <returns>The complete server table.</returns>
    private static TomlTable ToTable(McpServerDefinition server)
    {
        TomlTable table = new();
        if (server.Configuration is TomlTable original)
        {
            foreach (KeyValuePair<string, object> entry in original)
            {
                table.Add(entry.Key, entry.Value);
            }
        }

        _ = table.Remove("type");
        if (server.TransportType == "url")
        {
            table["url"] = server.Url;
            _ = table.Remove(CommandKey);
            _ = table.Remove("args");
        }
        else
        {
            table[CommandKey] = server.Command;
            TomlArray args = new();
            foreach (string argument in server.Args)
            {
                args.Add(argument);
            }

            table["args"] = args;
            _ = table.Remove("url");
        }

        table["enabled"] = server.IsEnabled;
        if (server.Env.Count > 0 || table.ContainsKey("env"))
        {
            TomlTable env = new();
            foreach (KeyValuePair<string, string> entry in server.Env)
            {
                env.Add(entry.Key, entry.Value);
            }

            table["env"] = env;
        }

        return table;
    }

    /// <summary>Reads a string field without expanding environment references.</summary>
    /// <param name="table">The server table.</param>
    /// <param name="key">The field name.</param>
    /// <returns>The unmodified field value.</returns>
    private static string GetString(TomlTable table, string key) => table.TryGetValue(key, out object? value)
        ? value as string ?? throw new FormatException($"MCP {key} must be a string.")
        : string.Empty;

    /// <summary>Converts a JSON object to a TOML table.</summary>
    /// <param name="value">The JSON object.</param>
    /// <returns>The TOML table.</returns>
    private static TomlTable ConvertObject(JObject value)
    {
        TomlTable table = new();
        foreach (JProperty property in value.Properties())
        {
            table.Add(property.Name, ConvertToken(property.Value));
        }

        return table;
    }

    /// <summary>Converts a JSON value without string interpolation.</summary>
    /// <param name="token">The JSON value.</param>
    /// <returns>The TOML compatible value.</returns>
    private static object ConvertToken(JToken token)
    {
        if (token is JObject obj)
        {
            return ConvertObject(obj);
        }

        if (token is JArray array)
        {
            TomlArray result = new();
            foreach (JToken item in array)
            {
                result.Add(ConvertToken(item));
            }

            return result;
        }

        return (token as JValue)?.Value ?? throw new FormatException("Null MCP configuration values cannot be represented in TOML.");
    }
}
