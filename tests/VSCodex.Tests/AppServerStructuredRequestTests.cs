// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using Newtonsoft.Json.Linq;
using VSCodex.Models;
using VSCodex.Services;

namespace VSCodex.Tests;

/// <summary>Verifies typed App Server request responses.</summary>
public sealed class AppServerStructuredRequestTests
{
    /// <summary>Input request method.</summary>
    private const string UserInputMethod = "item/tool/requestUserInput";

    /// <summary>Permissions request method.</summary>
    private const string PermissionsMethod = "item/permissions/requestApproval";

    /// <summary>Scope property.</summary>
    private const string ScopeValue = "scope";

    /// <summary>Permissions property.</summary>
    private const string PermissionsValue = "permissions";

    /// <summary>Verifies the response boundary.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UserInputUsesQuestionIdsAndAnswerArrays()
    {
        ElicitationForm form = ElicitationForm.CreateForServerRequest(
            UserInputMethod,
            JObject.Parse("""{"questions":[{"id":"destination","header":"Target","question":"Where?","isOther":true,"isSecret":false,"options":null}]}"""))!;
        form.Fields[0].Value = "staging";
        await Assert.That(form.TryBuildContent(out JObject? content, out _)).IsTrue();
        JObject response = ServerRequestProtocol.CreateResult(UserInputMethod, true, content, false);
        await Assert.That(response["answers"]?["destination"]?["answers"]?[0]?.Value<string>()).IsEqualTo("staging");
        await Assert.That(response.ContainsKey("decision")).IsFalse();
    }

    /// <summary>Verifies the response boundary.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task PermissionsGrantOnlyRequestedProfileAndDefaultToTurn()
    {
        ElicitationForm form = ElicitationForm.CreateForServerRequest(PermissionsMethod, JObject.Parse("""{"permissions":{"network":{"enabled":true},"fileSystem":null}}"""))!;
        await Assert.That(form.TryBuildContent(out JObject? content, out _)).IsTrue();
        JObject response = ServerRequestProtocol.CreateResult(PermissionsMethod, true, content, false);
        await Assert.That(response.Value<string>(ScopeValue)).IsEqualTo("turn");
        await Assert.That(response[PermissionsValue]?["network"]?["enabled"]?.Value<bool>()).IsTrue();
        await Assert.That(((JObject)response[PermissionsValue]!).ContainsKey("fileSystem")).IsFalse();
        form.Fields[0].Value = "session";
        await Assert.That(form.TryBuildContent(out content, out _)).IsTrue();
        await Assert.That(content!.Value<string>(ScopeValue)).IsEqualTo("session");
    }

    /// <summary>Verifies the response boundary.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DecliningOrCancellingGrantsNoPermissions()
    {
        JObject content = JObject.Parse("""{"permissions":{"network":{"enabled":true}},"scope":"session"}""");
        foreach (bool cancel in new[] { false, true })
        {
            JObject response = ServerRequestProtocol.CreateResult(PermissionsMethod, false, content, cancel);
            await Assert.That(((JObject)response[PermissionsValue]!).Count).IsEqualTo(0);
            await Assert.That(response.Value<string>(ScopeValue)).IsEqualTo("turn");
        }
    }

    /// <summary>Verifies the response boundary.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SecretQuestionsAreMaskedAndDuplicateIdsBlockSubmission()
    {
        ElicitationForm form = ElicitationForm.CreateForServerRequest(
            UserInputMethod,
            JObject.Parse("""{"questions":[{"id":"token","isSecret":true},{"id":"token"}]}"""))!;
        await Assert.That(form.Fields[0].IsSecret).IsTrue();
        await Assert.That(form.TryBuildContent(out _, out _)).IsFalse();
    }
}
