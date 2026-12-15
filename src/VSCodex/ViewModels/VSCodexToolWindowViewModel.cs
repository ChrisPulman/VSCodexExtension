// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VSCodex.ViewModels;

/// <summary>Coordinates prompt submission, steering, queuing, interruption, pause, and resume.</summary>
public sealed partial class VSCodexToolWindowViewModel : ReactiveObject, IDisposable
{
    /// <summary>Submits prompt.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    private async Task SubmitPromptAsync()
    {
        await _joinableTaskFactory.SwitchToMainThreadAsync(default(CancellationToken));
        if (await HandleComposerControlAsync())
        {
            return;
        }

        bool flag = !IsRunning;
        if (flag)
        {
            flag = !(await EnsureCodexSdkReadyForRunAsync().ConfigureAwait(continueOnCapturedContext: true));
        }

        if (flag)
        {
            return;
        }

        string userPrompt = ExpandAssistantSlashCommand(Prompt);
        if (IsMcpDiscoveryPrompt(userPrompt))
        {
            ShowMcpServerList();
            SelectedToolTabIndex = Numeric4;
            IsToolPanelOpen = true;
            return;
        }

        if (!IsRunning)
        {
            Refresh();
            if (!EnsureWorkspaceReadyForRun())
            {
                return;
            }
        }
        else if (string.IsNullOrWhiteSpace(_workspace.CurrentWorkspaceRoot))
        {
            Status = "Visual Studio project context is still loading";
            return;
        }

        Prompt = string.Empty;
        if (IsRunning && _settingsStore.Current.DefaultFollowUpBehavior == FollowUpBehavior.Steer)
        {
            await SteerPromptTextAsync(userPrompt).ConfigureAwait(continueOnCapturedContext: true);
        }
        else
        {
            EnqueuePrompt(userPrompt);
        }
    }

    /// <summary>Submits alternate Follow Up.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    private async Task SubmitAlternateFollowUpAsync()
    {
        await _joinableTaskFactory.SwitchToMainThreadAsync(default(CancellationToken));
        string userPrompt = ExpandAssistantSlashCommand(Prompt);
        if (string.IsNullOrWhiteSpace(userPrompt) || !IsRunning)
        {
            return;
        }

        Prompt = string.Empty;
        if (_settingsStore.Current.DefaultFollowUpBehavior == FollowUpBehavior.Queue)
        {
            await SteerPromptTextAsync(userPrompt).ConfigureAwait(continueOnCapturedContext: true);
        }
        else
        {
            EnqueuePrompt(userPrompt);
        }
    }

    /// <summary>Performs the steer Prompt operation.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    private async Task SteerPromptAsync()
    {
        await _joinableTaskFactory.SwitchToMainThreadAsync(default(CancellationToken));
        string userPrompt = ExpandAssistantSlashCommand(Prompt);
        if (string.IsNullOrWhiteSpace(userPrompt))
        {
            return;
        }

        Prompt = string.Empty;
        await SteerPromptTextAsync(userPrompt).ConfigureAwait(continueOnCapturedContext: true);
    }

    /// <summary>Performs the steer Prompt Text operation.</summary>
    /// <param name="userPrompt">The user Prompt.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    private async Task SteerPromptTextAsync(string userPrompt)
    {
        if (!IsRunning || string.IsNullOrWhiteSpace(ThreadId))
        {
            Prompt = userPrompt;
            Status = "Steer is available after the active Codex turn has started.";
            return;
        }

        try
        {
            string? threadId = ThreadId;
            if (threadId is null || threadId.Trim().Length == 0)
            {
                throw new InvalidOperationException("The active Codex turn has no thread identifier.");
            }

            await _codex.SteerAsync(threadId, userPrompt, Attachments.ToList()).ConfigureAwait(continueOnCapturedContext: false);
            _ = AddMessage(CodexMessageRole.User, userPrompt);
            await _joinableTaskFactory.SwitchToMainThreadAsync(default(CancellationToken));
            Status = "Guidance added to the active Codex turn.";
        }
        catch (Exception ex)
        {
            await _joinableTaskFactory.SwitchToMainThreadAsync(default(CancellationToken));
            Prompt = userPrompt;
            Status = $"Could not steer the active turn: {ex.Message}";
        }
    }

    /// <summary>Performs the queue Prompt operation.</summary>
    private void QueuePrompt()
    {
        Microsoft.VisualStudio.Shell.ThreadHelper.ThrowIfNotOnUIThread();
        string userPrompt = ExpandAssistantSlashCommand(Prompt);
        if (string.IsNullOrWhiteSpace(userPrompt) || !ValidateApprovalPolicy())
        {
            return;
        }

        Prompt = string.Empty;
        EnqueuePrompt(userPrompt);
    }

    /// <summary>Checks the saved approval policy before a new turn can start.</summary>
    /// <returns>Whether the selected policy is supported.</returns>
    private bool ValidateApprovalPolicy()
    {
        if (_settingsStore.Current.UseNativeCodexPermissions || ApprovalPolicyRules.IsSupported(ApprovalPolicy))
        {
            return true;
        }

        Status = ApprovalPolicyRules.UnsupportedMessage(ApprovalPolicy);
        return false;
    }

    /// <summary>Performs the enqueue Prompt operation.</summary>
    /// <param name="userPrompt">The user Prompt.</param>
    /// <param name="reviewTarget">An explicit review target for this run, if provided.</param>
    private void EnqueuePrompt(string userPrompt, CodexReviewTarget? reviewTarget = null)
    {
        if (string.IsNullOrWhiteSpace(userPrompt))
        {
            return;
        }

        Microsoft.VisualStudio.Shell.ThreadHelper.ThrowIfNotOnUIThread();
        var queuedContext = PrepareQueuedPrompt(userPrompt, reviewTarget);
        if (queuedContext is null)
        {
            return;
        }

        _queuedPrompts.Enqueue(queuedContext);
        QueuedPromptCount = _queuedPrompts.Count;
        if (_isProcessingRunQueue)
        {
            Status = $"Queued VSCodex request ({QueuedPromptCount} waiting). You can keep editing the next prompt.";
            return;
        }

        _isProcessingRunQueue = true;
        IsRunning = true;
        Status = "Running VSCodex...";
        TaskObserver.FireAndForget(_joinableTaskFactory.RunAsync((Func<Task>)ProcessRunQueueAsync).Task);
    }

    /// <summary>Stops active Run.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    private async Task StopActiveRunAsync()
    {
        _stopRequested = true;
        _taskOrchestrator.Cancel();
        try
        {
            await _codex.InterruptAsync(ThreadId).ConfigureAwait(continueOnCapturedContext: false);
            await _joinableTaskFactory.SwitchToMainThreadAsync(default(CancellationToken));
            Status = (HasQueuedPrompts ? "Stopped the active VSCodex turn; queued follow-ups are preserved." : "Stopped the active VSCodex turn.");
        }
        catch (Exception ex)
        {
            await _joinableTaskFactory.SwitchToMainThreadAsync(default(CancellationToken));
            _stopRequested = false;
            Status = $"Could not stop the active VSCodex turn: {ex.Message}";
        }
    }

    /// <summary>Pauses active Run.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    private async Task PauseActiveRunAsync()
    {
        await _joinableTaskFactory.SwitchToMainThreadAsync(default(CancellationToken));
        if (!IsRunning || string.IsNullOrWhiteSpace(ThreadId) || string.IsNullOrWhiteSpace(_activeTurnId))
        {
            Status = "Pause is available after the active Codex turn has started.";
            return;
        }

        string threadId = ThreadId ?? string.Empty;
        ReactiveMemoryPauseCheckpoint checkpoint = CreatePauseCheckpoint(threadId);
        _pauseRequested = true;
        Status = "Interrupting the active turn before saving its ReactiveMemory checkpoint...";
        try
        {
            await _codex.InterruptAsync(threadId).ConfigureAwait(continueOnCapturedContext: false);
            ReactiveMemoryPauseCheckpointResult saved = await _reactiveMemory.SavePauseCheckpointAsync(checkpoint, _lifetime.Token).ConfigureAwait(continueOnCapturedContext: false);
            await _joinableTaskFactory.SwitchToMainThreadAsync(default(CancellationToken));
            if (!saved.Success || saved.Checkpoint is null)
            {
                _pauseRequested = false;
                _stopRequested = true;
                Status = $"The turn was interrupted, but its ReactiveMemory checkpoint was not saved: {saved.Message}";
                _ = AddMessage(CodexMessageRole.Error, Status, persist: false);
                return;
            }

            _pausedCheckpoint = saved.Checkpoint;
            IsPaused = true;
            Status = "Paused. Context and queued follow-ups are saved in ReactiveMemory.";
            _ = AddMessage(CodexMessageRole.Memory, Status, persist: false);
        }
        catch (Exception ex)
        {
            await _joinableTaskFactory.SwitchToMainThreadAsync(default(CancellationToken));
            _pauseRequested = false;
            _stopRequested = true;
            Status = $"Pause failed: {ex.Message}";
            _ = AddMessage(CodexMessageRole.Error, Status, persist: false);
        }
    }

    /// <summary>Creates the durable checkpoint for the active turn.</summary>
    /// <param name="threadId">The active thread identifier.</param>
    /// <returns>The populated checkpoint.</returns>
    private ReactiveMemoryPauseCheckpoint CreatePauseCheckpoint(string threadId)
    {
        WorkspaceIdentity identity =
            CloneWorkspaceIdentity(_workspace.CurrentWorkspaceIdentity) ?? new WorkspaceIdentity();
        ChatMessage? lastAssistant = Messages.LastOrDefault(
            (message) => message.Role == CodexMessageRole.Assistant);
        ReactiveMemoryPauseCheckpoint checkpoint = new()
        {
            WorkspaceIdentityId = identity.Id,
            WorkspaceName = identity.Name,
            WorkspaceRoot = identity.RootPath,
            MemoryRoot = identity.MemoryRoot,
            ChatId = _session.Id,
            ThreadId = threadId,
            TurnId = _activeTurnId,
            OperationId = _activeOperationId,
            PauseReason = "User paused the active VSCodex turn.",
            Prompt = _activePrompt,
            PartialResponse = _activeStreamingResponse?.Detail ?? lastAssistant?.Content ?? string.Empty,
            Context = BuildPauseContext()
        };
        checkpoint.QueuedPrompts.AddRange(_queuedPrompts.Select(context => context.Prompt));
        return checkpoint;
    }

    /// <summary>Resumes paused Run.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    private async Task ResumePausedRunAsync()
    {
        await _joinableTaskFactory.SwitchToMainThreadAsync(default(CancellationToken));
        ReactiveMemoryPauseCheckpoint? checkpoint = _pausedCheckpoint;
        if (!IsPaused || checkpoint is null)
        {
            Status = "There is no paused VSCodex checkpoint to resume.";
            return;
        }

        Status = "Restoring the paused context from ReactiveMemory...";
        ReactiveMemoryPauseCheckpointResult restored = await _reactiveMemory.RestorePauseCheckpointAsync(
            new ReactiveMemoryPauseCheckpointQuery
            {
                CheckpointId = checkpoint.CheckpointId,
                MemoryDrawerId = checkpoint.MemoryDrawerId,
                WorkspaceIdentityId = checkpoint.WorkspaceIdentityId,
                WorkspaceName = checkpoint.WorkspaceName,
                WorkspaceRoot = checkpoint.WorkspaceRoot,
                MemoryRoot = checkpoint.MemoryRoot,
                ChatId = checkpoint.ChatId,
                ThreadId = checkpoint.ThreadId,
                TurnId = checkpoint.TurnId,
                OperationId = checkpoint.OperationId
            },
            _lifetime.Token).ConfigureAwait(continueOnCapturedContext: false);
        await _joinableTaskFactory.SwitchToMainThreadAsync(default(CancellationToken));
        if (!restored.Success || restored.Checkpoint is null)
        {
            Status = $"Could not restore the paused ReactiveMemory checkpoint: {restored.Message}";
            return;
        }

        ReactiveMemoryPauseCheckpoint restoredCheckpoint = restored.Checkpoint;
        _queuedPrompts.Clear();
        var resumeContext = PrepareQueuedPrompt(BuildResumePrompt(restoredCheckpoint));
        if (resumeContext is not null)
        {
            _queuedPrompts.Enqueue(resumeContext);
        }

        foreach (string queuedPrompt in restoredCheckpoint.QueuedPrompts.Where((prompt) => !string.IsNullOrWhiteSpace(prompt)))
        {
            var restoredContext = PrepareQueuedPrompt(queuedPrompt);
            if (restoredContext is not null)
            {
                _queuedPrompts.Enqueue(restoredContext);
            }
        }

        QueuedPromptCount = _queuedPrompts.Count;
        _pausedCheckpoint = null;
        _pauseRequested = false;
        IsPaused = false;
        _isProcessingRunQueue = true;
        IsRunning = true;
        Status = "Resuming VSCodex from its ReactiveMemory checkpoint...";
        TaskObserver.FireAndForget(_joinableTaskFactory.RunAsync((Func<Task>)ProcessRunQueueAsync).Task);
    }

    /// <summary>Builds the continuation prompt stored for a paused turn.</summary>
    /// <param name="checkpoint">The restored checkpoint.</param>
    /// <returns>The continuation prompt.</returns>
    private string BuildResumePrompt(ReactiveMemoryPauseCheckpoint checkpoint)
    {
        string separator = Environment.NewLine + Environment.NewLine;
        return string.Concat(
            "Resume the interrupted task from the durable ReactiveMemory checkpoint. ",
            "Continue the original request without repeating completed work.",
            separator,
            "Original request:",
            Environment.NewLine,
            checkpoint.Prompt,
            separator,
            "Saved context:",
            Environment.NewLine,
            checkpoint.Context);
    }

    /// <summary>Performs the process Run Queue operation.</summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    private async Task ProcessRunQueueAsync()
    {
        try
        {
            while (true)
            {
                await _joinableTaskFactory.SwitchToMainThreadAsync(default(CancellationToken));
                if (_queuedPrompts.Count != 0 && !_pauseRequested && !_stopRequested)
                {
                    QueuedPromptContext nextPrompt = _queuedPrompts.Dequeue();
                    QueuedPromptCount = _queuedPrompts.Count;
                    await ProcessQueuedPromptAsync(nextPrompt).ConfigureAwait(continueOnCapturedContext: true);
                    continue;
                }

                break;
            }
        }
        finally
        {
            await _joinableTaskFactory.SwitchToMainThreadAsync(default(CancellationToken));
            _isProcessingRunQueue = false;
            QueuedPromptCount = _queuedPrompts.Count;
            bool shouldRemainStopped = _pauseRequested || _stopRequested;
            _stopRequested = false;
            if (QueuedPromptCount > 0 && !shouldRemainStopped)
            {
                _isProcessingRunQueue = true;
                IsRunning = true;
                TaskObserver.FireAndForget(_joinableTaskFactory.RunAsync((Func<Task>)ProcessRunQueueAsync).Task);
            }
            else
            {
                IsRunning = false;
            }
        }
    }

    /// <summary>Processes one queued prompt against the active Visual Studio workspace.</summary>
    /// <param name="context">The enqueue-time prompt snapshot.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    private async Task ProcessQueuedPromptAsync(QueuedPromptContext context)
    {
        await _joinableTaskFactory.SwitchToMainThreadAsync(default(CancellationToken));
        context.RunRoot = BeginRunActivity(context.Prompt);
        if (context.ThreadId is null && string.Equals(context.WorkspaceIdentity.Id, _workspace.CurrentWorkspaceIdentity.Id, StringComparison.Ordinal))
        {
            context.ThreadId = ThreadId;
        }

        _pendingUserActivityPromptToSuppress = context.Prompt;

        IDisposable progressSubscription = StartRunProgress(
            $"Preparing request for {context.WorkspaceRoot}");
        try
        {
            await ExecuteQueuedPromptAsync(context).ConfigureAwait(continueOnCapturedContext: false);
        }
        catch (OperationCanceledException) when (_stopRequested || _pauseRequested)
        {
            CompleteInterruptedPrompt(context);
        }
        catch (Exception exception)
        {
            HandleQueuedPromptFailure(context, exception);
        }
        finally
        {
            progressSubscription.Dispose();
            ResetQueuedPromptState();
        }
    }

    /// <summary>Prepares immutable state for one queued prompt.</summary>
    /// <param name="userPrompt">The user prompt.</param>
    /// <param name="reviewTarget">An explicit review target for this run, if provided.</param>
    /// <returns>The prepared context, or <see langword="null"/> when no workspace is available.</returns>
    private QueuedPromptContext? PrepareQueuedPrompt(string userPrompt, CodexReviewTarget? reviewTarget = null)
    {
        _workspace.RefreshWorkspaceIdentity();
        RaiseWorkspaceDisplayProperties();
        if (!EnsureWorkspaceReadyForRun())
        {
            _ = AddMessage(
                CodexMessageRole.Error,
                "VSCodex cannot run because Visual Studio has not provided a solution or repository folder project root yet.");
            return null;
        }

        ApplyCurrentWorkspaceToSession();
        string? threadId = ThreadId;
        var options = CreateRunOptions();
        options.ReviewTarget = reviewTarget;
        options.UseMultiAgentOrchestration &= reviewTarget is null;
        return new QueuedPromptContext
        {
            Prompt = userPrompt,
            WorkspaceRoot = _workspace.CurrentWorkspaceRoot,
            WorkspaceName = _workspace.CurrentWorkspaceName,
            SolutionPath = _workspace.CurrentSolutionPath,
            MemoryRoot = _workspace.CurrentWorkspaceMemoryRoot,
            WorkspaceIdentity = CloneWorkspaceIdentity(_workspace.CurrentWorkspaceIdentity)
                ?? new WorkspaceIdentity(),
            ThreadId = threadId,
            HashReferences = options.IncludeWorkspaceContext
                ? _workspace.ResolveMentions(userPrompt, Numeric12000).Concat(_workspace.ResolveHashReferences(userPrompt, Numeric12000)).ToList()
                : [],
            SelectedAgents = ApplyModelSelection(AgentRoles.Where((agent) => agent.IsEnabled)).ToList(),
            Skills = Skills.Where((skill) => skill.IsEnabled).ToList(),
            McpServers = McpServers.Where((server) => server.IsEnabled).ToList(),
            Attachments = reviewTarget is null ? Attachments.ToList() : [],
            Options = options,
            SolutionContext = options.IncludeWorkspaceContext ? _workspace.CaptureSolutionContext() : null
        };
    }

    /// <summary>Creates a stable option snapshot for a queued prompt.</summary>
    /// <returns>The run option snapshot.</returns>
    private CodexRunOptions CreateRunOptions()
    {
        ExtensionSettings settings = _settingsStore.Current;
        string effectiveModel = EffectiveMainModel();
        CodexRunMode mode = Mode;
        string failoverModel = FailoverModel;
        ApprovalPolicy approvalPolicy = ApprovalPolicy;
        SandboxMode sandboxMode = SandboxMode;
        CodexTransportKind transport = Transport;
        bool useAgents = UseMultiAgentOrchestration;
        int agentConcurrency = MaxAgentConcurrency;
        AgentExecutionStrategy strategy = AgentStrategy;
        bool budgetSelection = BudgetDrivenModelSelection;
        string budgetModel = BudgetModel;
        return new CodexRunOptions
        {
            Mode = mode,
            Model = effectiveModel,
            FailoverModel = failoverModel,
            ReasoningEffort = CodexModelCatalog.ResolveReasoningEffort(
                effectiveModel,
                SelectedReasoning),
            Verbosity = SelectedVerbosity,
            ServiceTier = settings.DefaultServiceTier,
            ApprovalPolicy = approvalPolicy,
            SandboxMode = sandboxMode,
            UseNativeCodexPermissions = settings.UseNativeCodexPermissions,
            Transport = transport,
            UseMultiAgentOrchestration = useAgents,
            MaxAgentConcurrency = agentConcurrency,
            AgentStrategy = strategy,
            OrchestrationModel = EffectiveOrchestrationModel(),
            BudgetDrivenModelSelection = budgetSelection,
            BudgetModel = budgetModel
        };
    }

    /// <summary>Executes one prepared queued prompt.</summary>
    /// <param name="context">The prepared run context.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    private async Task ExecuteQueuedPromptAsync(QueuedPromptContext context)
    {
        Status = QueuedPromptCount > 0
            ? $"Running VSCodex ({QueuedPromptCount} queued). You can keep editing the next prompt."
            : "Running VSCodex...";
        _ = AddMessage(CodexMessageRole.User, context.Prompt);
        AddRunSetupActivities(context);
        ReactiveMemoryCallResult memoryReaction =
            await ReactToMemoryAsync(context).ConfigureAwait(continueOnCapturedContext: false);
        CodexRunRequest request =
            await BuildRunRequestAsync(context, memoryReaction).ConfigureAwait(continueOnCapturedContext: false);
        _activeOperationId = request.OperationId;
        _activePrompt = context.Prompt;
        await UpdateModelEstimateAsync(request).ConfigureAwait(continueOnCapturedContext: false);
        SetRunProgress("Sending request to Codex. Longer project analysis can take several minutes.");
        Task<CodexRunResult> runTask = context.Options.UseMultiAgentOrchestration
            ? _taskOrchestrator.RunAsync(request)
            : _codex.RunAsync(request);
        CodexRunResult result = await runTask.ConfigureAwait(continueOnCapturedContext: false);
        if (_pauseRequested || _stopRequested)
        {
            FinishRunProgress(_pauseRequested ? "Paused" : "Stopped");
            return;
        }

        await ProcessCodexResultAsync(context, result).ConfigureAwait(continueOnCapturedContext: false);
    }

    /// <summary>Adds setup activity rows for a queued prompt.</summary>
    /// <param name="context">The prepared run context.</param>
    private void AddRunSetupActivities(QueuedPromptContext context)
    {
        _ = AddRunActivity(
            RunActivityKind.Agent,
            "Run started",
            $"Mode: {context.Options.Mode}{Environment.NewLine}Model: {context.Options.Model}");
        AddNamedRunActivities(
            context.SelectedAgents.Select((agent) => $"- {agent.Name} ({agent.Role})"),
            RunActivityKind.Agent,
            "Selected agents");
        AddNamedRunActivities(
            context.Skills.Select((skill) => $"- {skill.Name}"),
            RunActivityKind.Skill,
            "Enabled skills");
        AddNamedRunActivities(
            context.McpServers.Select((server) => $"- {server.Name}"),
            RunActivityKind.Mcp,
            "Available MCP servers");
    }

    /// <summary>Adds a run activity when the supplied values are not empty.</summary>
    /// <param name="values">The formatted activity values.</param>
    /// <param name="kind">The activity kind.</param>
    /// <param name="title">The activity title.</param>
    private void AddNamedRunActivities(
        IEnumerable<string> values,
        RunActivityKind kind,
        string title)
    {
        string[] rows = values.ToArray();
        if (rows.Length == 0)
        {
            return;
        }

        _ = AddRunActivity(kind, title, string.Join(Environment.NewLine, rows));
    }

    /// <summary>Loads ReactiveMemory context for a queued prompt.</summary>
    /// <param name="context">The prepared run context.</param>
    /// <returns>The ReactiveMemory result.</returns>
    private async Task<ReactiveMemoryCallResult> ReactToMemoryAsync(QueuedPromptContext context)
    {
        SetRunProgress("Updating ReactiveMemory context");
        ReactiveMemoryCallResult reaction = await _reactiveMemory.ReactToPromptAsync(
            context.Prompt,
            context.WorkspaceIdentity,
            context.ThreadId).ConfigureAwait(continueOnCapturedContext: false);
        SetRunProgress(reaction.Success
            ? reaction.Message
            : "ReactiveMemory unavailable; continuing with local context");
        _ = AddRunActivity(
            RunActivityKind.Mcp,
            "ReactiveMemory prompt context",
            reaction.Message,
            string.Empty);
        if (!string.IsNullOrWhiteSpace(reaction.ContextText))
        {
            _ = AddMessage(
                CodexMessageRole.Memory,
                "Recovered ReactiveMemory context for this project.",
                persist: false);
        }

        return reaction;
    }

    /// <summary>Builds the orchestrator request for a queued prompt.</summary>
    /// <param name="context">The prepared run context.</param>
    /// <param name="memoryReaction">The ReactiveMemory result.</param>
    /// <returns>The prepared request.</returns>
    private async Task<CodexRunRequest> BuildRunRequestAsync(
        QueuedPromptContext context,
        ReactiveMemoryCallResult memoryReaction)
    {
        SetRunProgress("Resolving VSCodex references and attachments");
        List<WorkspaceFileReference> workspaceFiles = await Task.Run(
            () => ResolveWorkspaceFiles(context)).ConfigureAwait(continueOnCapturedContext: false);
        AddNamedRunActivities(
            workspaceFiles.Select((file) => $"- {file.ReferenceKey}"),
            RunActivityKind.Agent,
            "Resolved prompt references");
        IReadOnlyList<MemoryEntry> memories = await Task.Run(
            () => _memoryStore.Search(context.Prompt, Numeric10))
            .ConfigureAwait(continueOnCapturedContext: false);
        return new CodexRunRequest
        {
            Prompt = context.Prompt,
            ThreadId = context.ThreadId,
            WorkspaceRoot = context.WorkspaceRoot,
            WorkspaceName = context.WorkspaceName,
            WorkspaceSolutionPath = context.SolutionPath,
            WorkspaceMemoryRoot = context.MemoryRoot,
            ReactiveMemoryContext = memoryReaction.ContextText,
            WorkspaceIdentity = context.WorkspaceIdentity,
            SolutionContext = context.SolutionContext,
            Options = context.Options,
            Attachments = context.Attachments,
            Skills = context.Skills,
            Memories = memories,
            McpServers = context.McpServers,
            WorkspaceFiles = workspaceFiles,
            AgentRoles = context.SelectedAgents
        };
    }

    /// <summary>Resolves and de-duplicates prompt workspace references.</summary>
    /// <param name="context">The prepared run context.</param>
    /// <returns>The resolved references.</returns>
    private List<WorkspaceFileReference> ResolveWorkspaceFiles(QueuedPromptContext context)
    {
        return context.HashReferences
            .GroupBy(
                (reference) => string.IsNullOrWhiteSpace(reference.ReferenceKey)
                    ? reference.Path
                    : reference.ReferenceKey,
                StringComparer.OrdinalIgnoreCase)
            .Select((group) => group.First())
            .ToList();
    }

    /// <summary>Updates the model estimate for a prepared request.</summary>
    /// <param name="request">The prepared request.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    private async Task UpdateModelEstimateAsync(CodexRunRequest request)
    {
        ModelUsageEstimate estimate = await Task.Run(
            () => _modelAnalytics.Estimate(request)).ConfigureAwait(continueOnCapturedContext: false);
        RunOnUiThread(() => ModelEstimate = estimate);
    }

    /// <summary>Processes the completed Codex result.</summary>
    /// <param name="context">The prepared run context.</param>
    /// <param name="result">The completed result.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    private async Task ProcessCodexResultAsync(
        QueuedPromptContext context,
        CodexRunResult result)
    {
        RunOnUiThread(() =>
        {
            UpdateRateLimitsFromJson(result.RawJson);
            ThreadId = result.ThreadId ?? ThreadId;
        });
        CompleteStreamingResponse(result);
        _ = AddMessage(
            CodexMessageRole.Assistant,
            string.IsNullOrWhiteSpace(result.FinalResponse)
                ? _activeStreamingResponse?.Detail ?? string.Empty
                : result.FinalResponse,
            persist: true,
            _activeStreamingResponse is null);
        await SaveRunDiaryAsync(context, result).ConfigureAwait(continueOnCapturedContext: false);
        SetRunProgress("Collecting changed files");
        IReadOnlyList<ChangedFileActivity> changedFiles = await Task.Run(
            () => CollectChangedFilesForWorkspace(context.WorkspaceRoot))
            .ConfigureAwait(continueOnCapturedContext: false);
        AddChangedFilesActivity(changedFiles);
        FinishRunProgress(result.UsedFallback ? "Completed using CLI fallback" : "Completed");
        CompleteQueuedPromptOnUiThread(context, result);
    }

    /// <summary>Finalizes the streaming response node.</summary>
    /// <param name="result">The completed result.</param>
    private void CompleteStreamingResponse(CodexRunResult result)
    {
        RunOnUiThread(() =>
        {
            if (_activeStreamingResponse is null)
            {
                return;
            }

            IReadOnlyList<string> responses = VSCodex.Core.Presentation.ResponsePresentation.GetCompletedResponses(
                _activeStreamingResponse.Detail,
                result.FinalResponse);
            _activeStreamingResponse.Detail = responses[0];
            if (responses.Count > 1)
            {
                _activeStreamingResponse.Title = "Earlier assistant response";
                _activeStreamingResponse.IsExpanded = false;
                _ = AddMessage(CodexMessageRole.Assistant, responses[0], persist: true, appendToActivity: false);
                _activeStreamingResponse = AddRunActivity(RunActivityKind.Assistant, "Final assistant response", responses[1]);
            }
            else
            {
                _activeStreamingResponse.Title = "Final assistant response";
            }
        });
    }

    /// <summary>Writes the completed run to the ReactiveMemory diary.</summary>
    /// <param name="context">The prepared run context.</param>
    /// <param name="result">The completed result.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    private async Task SaveRunDiaryAsync(
        QueuedPromptContext context,
        CodexRunResult result)
    {
        SetRunProgress("Saving ReactiveMemory diary");
        ReactiveMemoryCallResult diary = await _reactiveMemory.WriteDiaryAsync(
            context.Prompt,
            result.FinalResponse,
            context.WorkspaceIdentity,
            ThreadId).ConfigureAwait(continueOnCapturedContext: false);
        _ = AddRunActivity(RunActivityKind.Mcp, "ReactiveMemory diary", diary.Message);
        if (diary.Success)
        {
            return;
        }

        _ = AddMessage(
            CodexMessageRole.Memory,
            $"ReactiveMemory diary was not saved: {diary.Message}",
            persist: false);
    }

    /// <summary>Completes a queued prompt on the UI thread.</summary>
    /// <param name="context">The prepared run context.</param>
    /// <param name="result">The completed result.</param>
    private void CompleteQueuedPromptOnUiThread(
        QueuedPromptContext context,
        CodexRunResult result)
    {
        RunOnUiThread(() =>
        {
            Status = result.UsedFallback ? "Complete using CLI fallback" : "Complete";
            context.RunRoot.CompletedAt = _timeProvider.GetLocalNow();
            UpdateRunActivityElapsed(context.RunRoot);
            CompleteRunActivityPresentation(context.RunRoot);
            _session.ThreadId = ThreadId;
            if (string.IsNullOrWhiteSpace(_session.Title))
            {
                _session.Title = DeriveSessionTitle(_session);
            }

            _sessionStore.Save(_session);
            RefreshHistory();
        });
    }

    /// <summary>Completes an explicitly interrupted turn without recording an application failure.</summary>
    /// <param name="context">The originating request.</param>
    private void CompleteInterruptedPrompt(QueuedPromptContext context)
    {
        string outcome = _pauseRequested ? "Paused" : "Stopped";
        FinishRunProgress(outcome);
        RunOnUiThread(() =>
        {
            context.RunRoot.CompletedAt = _timeProvider.GetLocalNow();
            UpdateRunActivityElapsed(context.RunRoot);
            CompleteRunActivityPresentation(context.RunRoot);
            Status = outcome;
            if (_activeStreamingResponse is { } response && !string.IsNullOrWhiteSpace(response.Detail))
            {
                _ = AddMessage(CodexMessageRole.Assistant, response.Detail, persist: true, appendToActivity: false);
            }

            _session.ThreadId = ThreadId;
            _sessionStore.Save(_session);
            RefreshHistory();
        });
    }

    /// <summary>Records a queued prompt failure.</summary>
    /// <param name="context">The prepared run context.</param>
    /// <param name="exception">The run failure.</param>
    private void HandleQueuedPromptFailure(
        QueuedPromptContext context,
        Exception exception)
    {
        var explanation = RunFailureMessageFormatter.Format(exception);
        _ = Microsoft.VisualStudio.Shell.ActivityLog.TryLogError(nameof(VSCodexToolWindowViewModel), exception.ToString());
        FinishRunProgress($"Failed: {explanation}");
        _ = AddMessage(CodexMessageRole.Error, $"{explanation} Review any changes before retrying. Full diagnostics are in the Visual Studio activity log.");
        RunOnUiThread(() =>
        {
            context.RunRoot.CompletedAt = _timeProvider.GetLocalNow();
            UpdateRunActivityElapsed(context.RunRoot);
            CompleteRunActivityPresentation(context.RunRoot);
            Status = $"Failed: {explanation}";
        });
    }

    /// <summary>Clears transient state after one queued prompt.</summary>
    private void ResetQueuedPromptState()
    {
        _activeRunActivity = null;
        _activeProgressNode = null;
        _activeStreamingResponse = null;
        _pendingUserActivityPromptToSuppress = string.Empty;
        if (IsPaused)
        {
            return;
        }

        _activeTurnId = string.Empty;
        _activeOperationId = string.Empty;
        _activePrompt = string.Empty;
    }

    /// <summary>Builds pause Context.</summary>
    /// <returns>The build Pause Context result.</returns>
    private string BuildPauseContext()
    {
        IEnumerable<string> entries = Messages
            .Where((message) => !message.IsTransient)
            .Reverse()
            .Take(Numeric40)
            .Reverse()
            .Select((message) => $"{message.Role}: {message.Content}");
        return string.Join(Environment.NewLine + Environment.NewLine, entries);
    }

    /// <summary>Performs the respond To Approval operation.</summary>
    /// <param name="request">The request.</param>
    /// <param name="approve">The approve.</param>
    /// <param name="cancel">Whether to cancel elicitation.</param>
    /// <returns>A task that represents the asynchronous operation.</returns>
    private async Task RespondToApprovalAsync(ApprovalRequest request, bool approve, bool cancel = false)
    {
        if (request?.IsPending != true)
        {
            return;
        }

        if (!IsApprovalRequest(request.Method))
        {
            Status = "This Codex request requires structured input that is not a yes/no approval.";
            return;
        }

        JObject? content = null;
        if (approve && request.Form is not null && !request.Form.TryBuildContent(out content, out string error))
        {
            Status = error;
            return;
        }

        request.IsPending = false;
        try
        {
            await _codex.RespondToServerRequestAsync(request.ServerRequestId ?? new JValue(request.Id), request.Method, approve, content, cancel).ConfigureAwait(continueOnCapturedContext: false);
            await _joinableTaskFactory.SwitchToMainThreadAsync(default(CancellationToken));
            request.IsPending = false;
            _ = ApprovalRequests.Remove(request);
            var responseStatus = approve ? "Approved Codex request." : "Declined Codex request.";
            Status = cancel ? "Cancelled Codex request." : responseStatus;
        }
        catch (Exception ex)
        {
            await _joinableTaskFactory.SwitchToMainThreadAsync(default(CancellationToken));
            request.IsPending = true;
            Status = $"Could not answer the Codex approval request: {ex.Message}";
        }
    }

    /// <summary>Refreshes the operation.</summary>
    private void Refresh()
    {
        try
        {
            Status = "Refreshing VSCodex workspace context...";
            string previousIdentity = _lastWorkspaceIdentityId;
            _workspace.Refresh();
            RaiseWorkspaceDisplayProperties();
            string currentIdentity = _workspace.CurrentWorkspaceIdentity.Id;
            if (!string.IsNullOrWhiteSpace(currentIdentity) && !string.Equals(_lastWorkspaceSettingsId, currentIdentity, StringComparison.OrdinalIgnoreCase))
            {
                _lastWorkspaceSettingsId = currentIdentity;
                ApplySettingsFromStore(_settingsStore.LoadForWorkspace(_workspace.CurrentWorkspaceIdentity));
            }

            if (!string.IsNullOrWhiteSpace(previousIdentity)
                && !string.Equals(
                    previousIdentity,
                    currentIdentity,
                    StringComparison.OrdinalIgnoreCase))
            {
                ThreadId = null;
                _codex.Cancel();
            }

            _lastWorkspaceIdentityId = currentIdentity;
            _memoryStore.LoadWorkspace(_workspace.CurrentWorkspaceRoot);
            string workspaceRoot = _workspace.CurrentWorkspaceRoot ?? string.Empty;
            _skillIndex.Refresh(
                _settingsStore.Current.SkillRoots.Concat(
                    [Path.Combine(workspaceRoot, ".codex", "skills")]));
            _mcpConfig.Refresh();
            Status = string.IsNullOrWhiteSpace(_workspace.CurrentWorkspaceRoot)
                ? "Visual Studio project context is still loading"
                : $"Refreshed VSCodex context for {_workspace.CurrentWorkspaceRoot}";
            RefreshRateLimitsInBackground();
        }
        catch (Exception ex)
        {
            Status = $"Refresh failed: {ex.Message}";
        }
    }
}
