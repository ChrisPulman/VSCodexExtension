// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System;
using System.Collections.Generic;
using System.Linq;

namespace VSCodex.Core.Models;

/// <summary>Provides the Codex application model and reasoning-effort catalog.</summary>
public static class CodexModelCatalog
{
    /// <summary>The primary model for offline setup.</summary>
    private const string OfflineDefaultModel = "gpt-6.2-sol";

    /// <summary>The lower-cost failover model for offline setup.</summary>
    private const string OfflineFailoverModel = "gpt-6.1-terra";

    /// <summary>Stores the current model identifiers.</summary>
    private static readonly string[] Models =
    {
        "gpt-6.3-astra",
        OfflineDefaultModel,
        "gpt-6.2-astra",
        OfflineFailoverModel,
        "gpt-6.1-sol",
        "gpt-6-astra",
        "gpt-6-sol",
        "gpt-6-luna"
    };

    /// <summary>Stores earlier suggestions still usable when advertised by an API account.</summary>
    private static readonly string[] PreviousModels =
    {
        "gpt-5.6-sol",
        "gpt-5.6-terra",
        "gpt-5.6-luna",
        "gpt-5.5",
        "gpt-5.4",
        "gpt-5.4-mini"
    };

    /// <summary>Stores the Sol and Terra effort identifiers.</summary>
    private static readonly string[] SolTerraEfforts = { "low", "medium", "high", "xhigh", "max", "ultra" };

    /// <summary>Stores Astra efforts including persistent work.</summary>
    private static readonly IReadOnlyList<string> AstraEffortValues = Array.AsReadOnly(new[] { "low", "medium", "high", "xhigh", "max", "ultra", "persistent" });

    /// <summary>Stores the Luna effort identifiers.</summary>
    private static readonly string[] LunaEfforts = { "low", "medium", "high", "xhigh", "max" };

    /// <summary>Stores the standard effort identifiers.</summary>
    private static readonly string[] StandardEfforts = { "low", "medium", "high", "xhigh" };

    /// <summary>Stores retired shipped model identifiers.</summary>
    private static readonly string[] LegacyModels =
    {
        "gpt-5.3-codex-spark",
        "gpt-5.4-codex",
        "gpt-5.3-codex",
        "gpt-5.2",
        "gpt-5.2-codex",
        "gpt-5.1-codex",
        "gpt-5-codex"
    };

    /// <summary>Stores the read-only Sol and Terra effort identifiers.</summary>
    private static readonly IReadOnlyList<string> SolTerraEffortValues = Array.AsReadOnly(SolTerraEfforts);

    /// <summary>Stores the read-only Luna effort identifiers.</summary>
    private static readonly IReadOnlyList<string> LunaEffortValues = Array.AsReadOnly(LunaEfforts);

    /// <summary>Stores the read-only standard effort identifiers.</summary>
    private static readonly IReadOnlyList<string> StandardEffortValues = Array.AsReadOnly(StandardEfforts);

    /// <summary>Stores the safe effort identifiers used for an unknown custom model.</summary>
    private static readonly IReadOnlyList<string> UnknownModelEffortValues = Array.AsReadOnly(["medium"]);

    /// <summary>Stores offline capabilities while runtime metadata remains authoritative.</summary>
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> OfflineEfforts =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["gpt-6.3-astra"] = AstraEffortValues,
            [OfflineDefaultModel] = SolTerraEffortValues,
            ["gpt-6.2-astra"] = SolTerraEffortValues,
            [OfflineFailoverModel] = SolTerraEffortValues,
            ["gpt-6.1-sol"] = SolTerraEffortValues,
            ["gpt-6-astra"] = SolTerraEffortValues,
            ["gpt-6-sol"] = SolTerraEffortValues,
            ["gpt-6-luna"] = LunaEffortValues,
            ["gpt-5.6-sol"] = SolTerraEffortValues,
            ["gpt-5.6-terra"] = SolTerraEffortValues,
            ["gpt-5.6-luna"] = LunaEffortValues,
            ["gpt-5.5"] = StandardEffortValues,
            ["gpt-5.4"] = StandardEffortValues,
            ["gpt-5.4-mini"] = StandardEffortValues,
            ["gpt-5.3-codex-spark"] = StandardEffortValues,
        };

    /// <summary>Stores the last complete account catalog, replaced atomically.</summary>
    private static volatile CodexRuntimeModel[] _runtimeModels = [];

    /// <summary>Gets the Codex Power default.</summary>
    public static string DefaultModel => (_runtimeModels.FirstOrDefault(model => model.IsDefault) ?? _runtimeModels.FirstOrDefault())?.Model ?? OfflineDefaultModel;

    /// <summary>Gets the default lower-cost failover model.</summary>
    public static string DefaultFailoverModel => ResolveModelSelection(OfflineFailoverModel, []);

    /// <summary>Gets the default model for lower-cost, repeatable work.</summary>
    public static string DefaultBudgetModel => ResolveModelSelection("gpt-6-luna", []);

    /// <summary>Gets the balanced reasoning default.</summary>
    public static string DefaultReasoningEffort => "medium";

    /// <summary>Gets the models exposed by the current Codex application.</summary>
    public static IReadOnlyList<string> SupportedModels => _runtimeModels.Length == 0
        ? Array.AsReadOnly(Models)
        : Array.AsReadOnly(_runtimeModels.Select(model => model.Model).ToArray());

    /// <summary>Gets the complete ordered reasoning-effort list used across the current catalog.</summary>
    public static IReadOnlyList<string> ReasoningEfforts { get; } = AstraEffortValues;

    /// <summary>Publishes a successfully discovered runtime catalog.</summary>
    /// <param name="models">The complete nonempty model list.</param>
    public static void SetRuntimeModels(IEnumerable<CodexRuntimeModel> models)
    {
        CodexRuntimeModel[] snapshot = models.Where(model => !string.IsNullOrWhiteSpace(model.Model)).ToArray();
        if (snapshot.Length == 0)
        {
            return;
        }

        _runtimeModels = snapshot;
    }

    /// <summary>Determines whether an identifier was shipped in the offline catalog.</summary>
    /// <param name="model">The identifier.</param>
    /// <returns>Whether it was a shipped choice.</returns>
    public static bool IsShippedModel(string? model) => Models.Concat(PreviousModels).Contains(model ?? string.Empty, StringComparer.OrdinalIgnoreCase);

    /// <summary>Resolves a saved choice against the last complete runtime catalog.</summary>
    /// <param name="model">The saved choice.</param>
    /// <param name="customModels">Explicit user-provided model identifiers.</param>
    /// <returns>The compatible saved choice or runtime default.</returns>
    public static string ResolveModelSelection(string? model, IEnumerable<string> customModels)
        => CodexRuntimeModel.ResolveSelection(model, _runtimeModels, customModels);

    /// <summary>Gets whether a model is part of the current Codex application catalog.</summary>
    /// <param name="model">The model identifier.</param>
    /// <returns><see langword="true"/> when the model is supported; otherwise, <see langword="false"/>.</returns>
    public static bool IsSupportedModel(string? model)
        => SupportedModels.Contains(model ?? string.Empty, StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets whether a model identifier is a retired shipped default.</summary>
    /// <param name="model">The model identifier.</param>
    /// <returns><see langword="true"/> when the identifier is retired; otherwise, <see langword="false"/>.</returns>
    public static bool IsLegacyModel(string? model)
        => LegacyModels.Contains(model ?? string.Empty, StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the supported efforts for a model.</summary>
    /// <param name="model">The model identifier.</param>
    /// <returns>The ordered model-specific efforts.</returns>
    public static IReadOnlyList<string> GetReasoningEfforts(string? model)
    {
        CodexRuntimeModel? runtime = _runtimeModels.FirstOrDefault(item => string.Equals(item.Model, model, StringComparison.OrdinalIgnoreCase));
        if (runtime is not null)
        {
            return runtime.ReasoningEfforts.Count > 0 ? runtime.ReasoningEfforts : Array.AsReadOnly(new[] { runtime.DefaultReasoningEffort });
        }

        return OfflineEfforts.TryGetValue((model ?? string.Empty).Trim(), out IReadOnlyList<string>? efforts)
            ? efforts
            : UnknownModelEffortValues;
    }

    /// <summary>Resolves an effort to a valid value for a model.</summary>
    /// <param name="model">The model identifier.</param>
    /// <param name="effort">The requested effort.</param>
    /// <returns>A valid model-specific effort.</returns>
    public static string ResolveReasoningEffort(string? model, string? effort)
    {
        CodexRuntimeModel? runtime = _runtimeModels.FirstOrDefault(item => string.Equals(item.Model, model, StringComparison.OrdinalIgnoreCase));
        if (runtime is not null)
        {
            return runtime.ResolveReasoningEffort(effort);
        }

        IReadOnlyList<string> supported = GetReasoningEfforts(model);
        string requested = (effort ?? string.Empty).Trim().ToLowerInvariant();
        if (supported.Contains(requested, StringComparer.OrdinalIgnoreCase))
        {
            return requested;
        }

        return string.Equals(requested, "max", StringComparison.OrdinalIgnoreCase)
            || string.Equals(requested, "ultra", StringComparison.OrdinalIgnoreCase)
            || string.Equals(requested, "persistent", StringComparison.OrdinalIgnoreCase)
            ? supported[supported.Count - 1]
            : DefaultReasoningEffort;
    }
}
