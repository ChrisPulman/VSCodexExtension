// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace VSCodex.Models;

/// <summary>Describes a flat MCP form and validates the user's typed response.</summary>
public sealed class ElicitationForm
{
    /// <summary>Protocol property name.</summary>
    private const string PermissionsValue = "permissions";

    /// <summary>Protocol property name.</summary>
    private const string ScopeValue = "scope";

    /// <summary>Protocol property name.</summary>
    private const string TitleValue = "title";

    /// <summary>Protocol property name.</summary>
    private const string DescriptionValue = "description";

    /// <summary>Identifies the response payload.</summary>
    private string _responseMethod = string.Empty;

    /// <summary>Retains the requested permission boundary.</summary>
    private JObject? _requestedPermissions;

    /// <summary>Gets the fields requested by the server.</summary>
    /// <returns>The operation result.</returns>
    public List<ElicitationField> Fields { get; } = new();

    /// <summary>Gets the server's prompt.</summary>
    public string Message { get; private set; } = string.Empty;

    /// <summary>Gets an actionable explanation for unsupported schemas.</summary>
    public string UnsupportedReason { get; private set; } = string.Empty;

    /// <summary>Creates the typed editor for a supported App Server request.</summary>
    /// <param name="method">The server method.</param>
    /// <param name="parameters">The request parameters.</param>
    /// <returns>The supported request form.</returns>
    public static ElicitationForm? CreateForServerRequest(string method, JObject? parameters)
    {
        if (method == "mcpServer/elicitation/request")
        {
            return Create(parameters);
        }

        if (method == "item/permissions/requestApproval")
        {
            var form = new ElicitationForm
            {
                _responseMethod = method,
                _requestedPermissions = parameters?[PermissionsValue] as JObject,
                Message = $"Approve grants only the permissions shown below. Choose how long the grant lasts.\n{parameters?[PermissionsValue]?.ToString()}",
            };
            form.Fields.Add(new(ScopeValue, new JObject { ["type"] = "string", [TitleValue] = "Grant duration", ["enum"] = new JArray("turn", "session"), ["default"] = "turn" }, true));
            if (form._requestedPermissions is null)
            {
                form.UnsupportedReason = "The permission request is malformed. Decline to continue.";
            }

            return form;
        }

        return method == "item/tool/requestUserInput" ? CreateUserInput(method, parameters) : null;
    }

    /// <summary>Creates a form from MCP elicitation parameters.</summary>
    /// <param name="parameters">The parameters value.</param>
    /// <returns>The operation result.</returns>
    public static ElicitationForm Create(JObject? parameters)
    {
        try
        {
            return CreateCore(parameters);
        }
        catch (Exception ex) when (ex is ArgumentException || ex is FormatException || ex is InvalidCastException || ex is OverflowException)
        {
            return new ElicitationForm { UnsupportedReason = "The server supplied a malformed form schema. Choose Decline or Cancel to continue." };
        }
    }

    /// <summary>Validates all fields and builds correctly typed JSON content.</summary>
    /// <param name="content">The content value.</param>
    /// <param name="error">The error value.</param>
    /// <returns>The operation result.</returns>
    public bool TryBuildContent(out JObject? content, out string error)
    {
        content = null;
        error = UnsupportedReason;
        if (error.Length > 0)
        {
            return false;
        }

        var result = new JObject();
        foreach (ElicitationField field in Fields)
        {
            if (!field.TryRead(out JToken? value, out error))
            {
                return false;
            }

            if (value is not null)
            {
                result[field.Name] = value;
            }
        }

        if (_responseMethod == "item/tool/requestUserInput")
        {
            var answers = new JObject();
            foreach (JProperty answer in result.Properties())
            {
                answers[answer.Name] = new JObject { [nameof(answers)] = new JArray(answer.Value.DeepClone()) };
            }

            content = new JObject { [nameof(answers)] = answers };
        }
        else if (_responseMethod == "item/permissions/requestApproval")
        {
            var permissions = new JObject();
            foreach (JProperty permission in _requestedPermissions!.Properties().Where(p => p.Value.Type != JTokenType.Null))
            {
                permissions[permission.Name] = permission.Value.DeepClone();
            }

            content = new JObject { [nameof(permissions)] = permissions, [ScopeValue] = result[ScopeValue] };
        }
        else
        {
            content = result;
        }

        return true;
    }

    /// <summary>Creates the question editor.</summary>
    /// <param name="method">The response method.</param>
    /// <param name="parameters">The question parameters.</param>
    /// <returns>The question form.</returns>
    private static ElicitationForm CreateUserInput(string method, JObject? parameters)
    {
        var input = new ElicitationForm { _responseMethod = method, Message = "Answer the questions, then choose Approve to submit." };
        if (parameters?["questions"] is not JArray questions || questions.Count == 0)
        {
            input.UnsupportedReason = "The input request has no questions. Decline to continue.";
            return input;
        }

        foreach (JToken question in questions)
        {
            string? id = question.Value<string>("id");
            if (string.IsNullOrWhiteSpace(id) || input.Fields.Any(f => f.Name == id))
            {
                input.UnsupportedReason = "The input request contains invalid question identifiers. Decline to continue.";
                return input;
            }

            JObject definition = CreateQuestionDefinition(question, id!);
            input.Fields.Add(new(id!, definition, true) { IsSecret = question.Value<bool?>("isSecret") == true });
        }

        return input;
    }

    /// <summary>Builds a primitive question schema.</summary>
    /// <param name="question">The question.</param>
    /// <param name="id">The question identifier.</param>
    /// <returns>The editor schema.</returns>
    private static JObject CreateQuestionDefinition(JToken question, string id)
    {
        var definition = new JObject { ["type"] = "string", [TitleValue] = question.Value<string>("header") ?? id, [DescriptionValue] = question.Value<string>("question") ?? string.Empty };
        if (question["options"] is JArray options)
        {
            definition[DescriptionValue] += $"\n{string.Join("\n", options.Select(o => $"{o.Value<string>("label")}: {o.Value<string>(DescriptionValue)}"))}";
            if (question.Value<bool?>("isOther") != true && options.Count > 0)
            {
                definition["enum"] = new JArray(options.Select(o => o.Value<string>("label")));
            }
        }

        return definition;
    }

    /// <summary>Performs CreateCore.</summary>
    /// <param name="parameters">The parameters value.</param>
    /// <returns>The operation result.</returns>
    private static ElicitationForm CreateCore(JObject? parameters)
    {
        var form = new ElicitationForm { Message = parameters?.Value<string>("message") ?? string.Empty };
        JObject? schema = parameters?["requestedSchema"] as JObject;
        if (!IsFormMode(parameters) || schema?.Value<string>("type") != "object"
            || schema["properties"] is not JObject properties)
        {
            form.UnsupportedReason = "This request uses an unsupported form or URL mode. Choose Decline or Cancel to continue.";
            return form;
        }

        var allowedRoot = new[] { "type", "properties", "required", TitleValue, DescriptionValue, "$schema", "additionalProperties" };
        if (schema.Properties().Any(p => !allowedRoot.Contains(p.Name)))
        {
            form.UnsupportedReason = "This form uses unsupported object constraints. Choose Decline or Cancel to continue.";
            return form;
        }

        PopulateFields(form, schema, properties);
        return form;
    }

    /// <summary>Checks the requested elicitation mode.</summary>
    /// <param name="parameters">The request parameters.</param>
    /// <returns>Whether the server requested form mode.</returns>
    private static bool IsFormMode(JObject? parameters) => (parameters?.Value<string>("mode") ?? "form") == "form";

    /// <summary>Performs PopulateFields.</summary>
    /// <param name="form">The form value.</param>
    /// <param name="schema">The schema value.</param>
    /// <param name="properties">The properties value.</param>
    private static void PopulateFields(ElicitationForm form, JObject schema, JObject properties)
    {
        var required = schema["required"] as JArray ?? new JArray();
        foreach (JProperty property in properties.Properties())
        {
            if (property.Value is not JObject definition || !ElicitationField.IsSupported(definition))
            {
                form.UnsupportedReason = $"The field '{property.Name}' uses an unsupported schema. Choose Decline or Cancel to continue.";
                return;
            }

            form.Fields.Add(new(property.Name, definition, required.Any(r => r.Value<string>() == property.Name)));
        }

        if (required.Any(r => !properties.ContainsKey(r.Value<string>() ?? string.Empty)))
        {
            form.UnsupportedReason = "The form requires a field without a definition. Choose Decline or Cancel to continue.";
        }
    }
}
