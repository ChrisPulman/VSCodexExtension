// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using VSCodex.Services;

namespace VSCodex.Tests;

/// <summary>Exercises persisted sessions and terminal outcomes in the public exec protocol.</summary>
public sealed class CodexCliJsonParserTests
{
    /// <summary>Command snapshots retain identity, status, output and the terminal exit code.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Command_lifecycle_projects_typed_activity_with_complete_snapshots()
    {
        var parser = new CodexCliJsonParser("thread-1");
        var started = parser.ParseLine("""{"type":"item.started","item":{"id":"cmd-1","type":"command_execution","command":"dotnet build","aggregated_output":"","status":"in_progress"}}""");
        var updated = parser.ParseLine("""
            {"type":"item.updated",
            "item":{"id":"cmd-1","type":"command_execution","command":"dotnet build","aggregated_output":"Building 日本語","status":"in_progress"}}
            """);
        const string completedLine = """
            {"type":"item.completed",
            "item":{"id":"cmd-1","type":"command_execution","command":"dotnet build","aggregated_output":"Building 日本語\nFailed","exit_code":1,"status":"failed"}}
            """;
        var completed = parser.ParseLine(completedLine);
        await Assert.That(started.Count).IsEqualTo(1);
        await Assert.That(started[0].Type).IsEqualTo("command-execution");
        await Assert.That(started[0].OperationId).IsEqualTo("cmd-1");
        await Assert.That(updated[0].OperationId).IsEqualTo("cmd-1");
        await Assert.That(updated[0].Message).Contains("Building 日本語");
        await Assert.That(completed[0].Message).Contains("dotnet build");
        await Assert.That(completed[0].Message).Contains("Status: failed");
        await Assert.That(completed[0].Message).Contains("Exit code: 1");
        await Assert.That(completed[0].RawJson).IsEqualTo(completedLine);
        await Assert.That(completed[0].ThreadId).IsEqualTo("thread-1");
        await Assert.That(parser.Failure).IsNull();
        await Assert.That(parser.FinalResponse).IsEqualTo(string.Empty);
    }

    /// <summary>File activity includes every patch entry without replacing assistant streaming.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task File_changes_preserve_patch_status_paths_and_assistant_streaming()
    {
        var parser = new CodexCliJsonParser();
        _ = parser.ParseLine("""{"type":"item.updated","item":{"id":"message","type":"agent_message","text":"Applied"}}""");
        const string line = """
            {"type":"item.completed",
            "item":{"id":"patch-1","type":"file_change","changes":[
            {"path":"src/新 file.cs","kind":"add"},{"path":"old.cs","kind":"delete"},{"path":"existing.cs","kind":"update"}],"status":"completed"}}
            """;
        var changed = parser.ParseLine(line);
        var assistant = parser.ParseLine("""{"type":"item.completed","item":{"id":"message","type":"agent_message","text":"Applied changes"}}""");
        await Assert.That(changed.Count).IsEqualTo(1);
        await Assert.That(changed[0].Type).IsEqualTo("file-change");
        await Assert.That(changed[0].OperationId).IsEqualTo("patch-1");
        await Assert.That(changed[0].Message).Contains("Status: completed");
        await Assert.That(changed[0].Message).Contains("add: src/新 file.cs");
        await Assert.That(changed[0].Message).Contains("delete: old.cs");
        await Assert.That(changed[0].Message).Contains("update: existing.cs");
        await Assert.That(changed[0].RawJson).IsEqualTo(line);
        await Assert.That(assistant[0].Message).IsEqualTo(" changes");
        await Assert.That(parser.FinalResponse).IsEqualTo("Applied changes");
    }

    /// <summary>Unknown item types continue to surface as progress and failed patches remain explicit.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Other_items_and_failed_empty_patches_remain_observable()
    {
        var parser = new CodexCliJsonParser();
        var other = parser.ParseLine("""{"type":"item.started","item":{"id":"tool","type":"mcp_tool_call"}}""");
        var failed = parser.ParseLine("""{"type":"item.completed","item":{"id":"patch","type":"file_change","changes":[],"status":"failed"}}""");
        await Assert.That(other[0].Type).IsEqualTo("progress");
        await Assert.That(other[0].Message).Contains("mcp_tool_call");
        await Assert.That(failed[0].Type).IsEqualTo("file-change");
        await Assert.That(failed[0].Message).IsEqualTo("Status: failed");
        await Assert.That(parser.Failure).IsNull();
    }

    /// <summary>Preserves the thread and final response without exposing protocol JSON as text.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Completed_turn_preserves_session_and_assistant_text()
    {
        var parser = new CodexCliJsonParser();
        var started = parser.ParseLine("{\"type\":\"thread.started\",\"thread_id\":\"session-123\"}");
        _ = parser.ParseLine("{\"type\":\"item.completed\",\"item\":{\"id\":\"message-1\",\"type\":\"agent_message\",\"text\":\"Gr\u00fc\u00dfe \u65e5\u672c\u8a9e \ud83d\ude00\"}}");
        _ = parser.ParseLine("{\"type\":\"turn.completed\",\"usage\":{}}");
        await Assert.That(parser.ThreadId).IsEqualTo("session-123");
        await Assert.That(started[0].ThreadId).IsEqualTo("session-123");
        await Assert.That(parser.FinalResponse).IsEqualTo("Gr\u00fc\u00dfe \u65e5\u672c\u8a9e \ud83d\ude00");
        await Assert.That(parser.Completed).IsTrue();
        await Assert.That(parser.Failure).IsNull();
    }

    /// <summary>A completed item can follow updates without duplicating streamed text.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Message_updates_emit_only_new_text_and_keep_last_completed_response()
    {
        var parser = new CodexCliJsonParser("resumed-session");
        var updated = parser.ParseLine("{\"type\":\"item.updated\",\"item\":{\"id\":\"i1\",\"type\":\"agent_message\",\"text\":\"Hello\"}}");
        var completed = parser.ParseLine("{\"type\":\"item.completed\",\"item\":{\"id\":\"i1\",\"type\":\"agent_message\",\"text\":\"Hello world\"}}");
        await Assert.That(updated[0].Type).IsEqualTo("assistant-delta");
        await Assert.That(completed[0].Message).IsEqualTo(" world");
        await Assert.That(completed[0].ThreadId).IsEqualTo("resumed-session");
        await Assert.That(parser.FinalResponse).IsEqualTo("Hello world");
    }

    /// <summary>Protocol failure remains a failure even when a process subsequently exits normally.</summary>
    /// <returns>The assertion task.</returns>
    [Test]
    public async Task Failure_and_invalid_output_are_not_successful_turns()
    {
        var parser = new CodexCliJsonParser();
        _ = parser.ParseLine("{\"type\":\"turn.failed\",\"error\":{\"message\":\"quota exceeded\"}}");
        await Assert.That(parser.Failure).IsEqualTo("quota exceeded");
        await Assert.That(parser.Completed).IsFalse();
        var invalid = new CodexCliJsonParser();
        _ = invalid.ParseLine("not json");
        await Assert.That(invalid.Failure).IsEqualTo("Codex CLI emitted invalid JSON output.");
        await Assert.That(invalid.FinalResponse).IsEqualTo(string.Empty);
    }
}
