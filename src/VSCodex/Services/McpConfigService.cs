// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using VSCodex.Infrastructure;
using VSCodex.Models;

namespace VSCodex.Services;

/// <summary>Provides the mcp Config Service implementation.</summary>
public sealed class McpConfigService : IMcpConfigService
{
    /// <summary>The default durable memory server name.</summary>
    private const string PreferredReactiveMemoryServerName = "cp-reactivememory-mcp-server";

    /// <summary>The bundled memory server assembly.</summary>
    private const string CPReactiveMemoryMCPServerDllText = "CP.ReactiveMemory.MCP.Server.dll";

    /// <summary>The bundled memory directory.</summary>
    private const string ReactiveMemoryText = "ReactiveMemory";

    /// <summary>Stores the servers.</summary>
    private readonly BehaviorSubject<IReadOnlyList<McpServerDefinition>> _servers = new([]);

    /// <summary>Gets the servers.</summary>
    public IObservable<IReadOnlyList<McpServerDefinition>> Servers => _servers.AsObservable();

    /// <summary>Gets the snapshot.</summary>
    public IReadOnlyList<McpServerDefinition> Snapshot => _servers.Value;

    /// <summary>Refreshes the operation.</summary>
    public void Refresh()
    {
        string userCodexConfig = LocalPaths.UserCodexConfig;
        List<McpServerDefinition> list = McpConfigurationDocument.Read(CodexConfigFile.Read(userCodexConfig) ?? string.Empty).ToList();
        MarkRequiredServers(list);
        _servers.OnNext(list);
    }

    /// <summary>Saves the operation.</summary>
    /// <param name="servers">The servers.</param>
    public void Save(IEnumerable<McpServerDefinition> servers)
    {
        string path = LocalPaths.UserCodexConfig;
        List<McpServerDefinition> requested = servers.ToList();
        if (!requested.Any(server => server.Name.Equals(PreferredReactiveMemoryServerName, StringComparison.OrdinalIgnoreCase)))
        {
            requested.Add(CreateRequiredReactiveMemoryServer());
        }

        CodexConfigFile.Update(path, text => McpConfigurationDocument.Merge(text, requested));
        Refresh();
    }

    /// <summary>Reads server drafts from the standard JSON interchange document.</summary>
    /// <param name="json">The interchange document.</param>
    /// <returns>The imported drafts.</returns>
    public IReadOnlyList<McpServerDefinition> ImportJson(string json) => McpConfigurationDocument.Import(json);

    /// <summary>Exports server drafts as the standard JSON interchange document.</summary>
    /// <param name="servers">The drafts to export.</param>
    /// <returns>The interchange document.</returns>
    public string ExportJson(IEnumerable<McpServerDefinition> servers) => McpConfigurationDocument.Export(servers);

    /// <summary>Creates template.</summary>
    /// <param name="transportType">The transport Type.</param>
    /// <returns>The create Template result.</returns>
    public McpServerDefinition CreateTemplate(string transportType) => CreateTemplateCore(transportType);

    /// <summary>Marks required MCP servers.</summary>
    /// <param name="list">The configured servers.</param>
    private void MarkRequiredServers(IEnumerable<McpServerDefinition> list)
    {
        foreach (McpServerDefinition server in list)
        {
            if (server.Name.Equals(PreferredReactiveMemoryServerName, StringComparison.OrdinalIgnoreCase))
            {
                server.IsRequired = true;
                server.IsEnabled = true;
                server.Health = "required";
            }
        }
    }

    /// <summary>Creates template.</summary>
    /// <param name="transportType">The transport Type.</param>
    /// <returns>The create Template result.</returns>
    private McpServerDefinition CreateTemplateCore(string transportType)
    {
        HashSet<string> existingNames = new(Snapshot.Select((x) => x.Name), StringComparer.OrdinalIgnoreCase);
        string prefix = (string.Equals(transportType, "url", StringComparison.OrdinalIgnoreCase) ? "remote-mcp" : "local-mcp");
        int index = 1;
        string name = prefix;
        while (existingNames.Contains(name))
        {
            index++;
            name = $"{prefix}-{index.ToString(CultureInfo.InvariantCulture)}";
        }

        return new McpServerDefinition
        {
            Name = name,
            TransportType = (string.Equals(transportType, "url", StringComparison.OrdinalIgnoreCase) ? "url" : "stdio"),
            Command = (string.Equals(transportType, "url", StringComparison.OrdinalIgnoreCase) ? string.Empty : "npx"),
            Url = (string.Equals(transportType, "url", StringComparison.OrdinalIgnoreCase) ? "https://example.com/mcp" : string.Empty),
            IsEnabled = true,
            Health = "new"
        };
    }

    /// <summary>Builds reactive Memory Command.</summary>
    /// <param name="args">The args.</param>
    /// <returns>The build Reactive Memory Command result.</returns>
    private string BuildReactiveMemoryCommand(out IReadOnlyList<string> args)
    {
        string? bundledServer = FindBundledReactiveMemoryServer();
        if (bundledServer?.Trim().Length > 0)
        {
            args = [bundledServer];
            return "dotnet";
        }

        args = ["CP.ReactiveMemory.Mcp.Server@1.*", "--yes"];
        return "dnx";
    }

    /// <summary>Creates required Reactive Memory Server.</summary>
    /// <returns>The create Required Reactive Memory Server result.</returns>
    private McpServerDefinition CreateRequiredReactiveMemoryServer()
    {
        string command = BuildReactiveMemoryCommand(out var args);
        return new McpServerDefinition
        {
            Name = PreferredReactiveMemoryServerName,
            TransportType = "stdio",
            Command = command,
            ArgumentsText = string.Join(Environment.NewLine, args),
            IsEnabled = true,
            IsRequired = true,
            Health = "required"
        };
    }

    /// <summary>Finds bundled Reactive Memory Server.</summary>
    /// <returns>The find Bundled Reactive Memory Server result.</returns>
    private string? FindBundledReactiveMemoryServer()
    {
        string explicitServer = Environment.GetEnvironmentVariable("VSCODEX_REACTIVEMEMORY_SERVER_PATH");
        if (!string.IsNullOrWhiteSpace(explicitServer) && File.Exists(explicitServer))
        {
            return Path.GetFullPath(explicitServer);
        }

        string extensionRoot = Path.GetDirectoryName(typeof(McpConfigService).Assembly.Location) ?? string.Empty;
        string direct = new string[4]
        {
            Path.Combine(extensionRoot, ReactiveMemoryText, CPReactiveMemoryMCPServerDllText),
            Path.Combine(extensionRoot, ReactiveMemoryText, "CP.ReactiveMemory.Mcp.Server.dll"),
            Path.Combine(extensionRoot, CPReactiveMemoryMCPServerDllText),
            Path.Combine(extensionRoot, "CP.ReactiveMemory.Mcp.Server.dll")
        }.FirstOrDefault(File.Exists);
        if (!string.IsNullOrWhiteSpace(direct))
        {
            return direct;
        }

        string bundledRoot = Path.Combine(extensionRoot, ReactiveMemoryText);
        if (!Directory.Exists(bundledRoot))
        {
            return null;
        }

        try
        {
            return Directory.EnumerateFiles(bundledRoot, CPReactiveMemoryMCPServerDllText, SearchOption.AllDirectories).FirstOrDefault();
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
