// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using VSCodex.Models;
using VSCodex.Services;

namespace VSCodex.Tests;

/// <summary>Checks that legacy policies require an explicit choice before a run.</summary>
public sealed class ApprovalPolicyRulesTests
{
    /// <summary>Current policies preserve their documented wire values.</summary>
    /// <param name="policy">The selected policy.</param>
    /// <param name="value">The expected transport value.</param>
    /// <returns>A task that completes after assertions.</returns>
    [Test]
    [Arguments(ApprovalPolicy.OnRequest, "on-request")]
    [Arguments(ApprovalPolicy.Never, "never")]
    public async Task ToTransportValue_SupportedPolicy_PreservesChoice(ApprovalPolicy policy, string value)
    {
        await Assert.That(ApprovalPolicyRules.IsSupported(policy)).IsTrue();
        await Assert.That(ApprovalPolicyRules.ToTransportValue(policy)).IsEqualTo(value);
    }

    /// <summary>Saved legacy values are rejected without an automatic policy change.</summary>
    /// <param name="policy">The legacy policy.</param>
    /// <returns>A task that completes after assertions.</returns>
    [Test]
    [Arguments(ApprovalPolicy.Untrusted)]
    [Arguments(ApprovalPolicy.OnFailure)]
    public async Task ToTransportValue_LegacyPolicy_RequiresNewChoice(ApprovalPolicy policy)
    {
        await Assert.That(ApprovalPolicyRules.IsSupported(policy)).IsFalse();
        await Assert.That(() => ApprovalPolicyRules.ToTransportValue(policy)).Throws<InvalidOperationException>();
    }
}
