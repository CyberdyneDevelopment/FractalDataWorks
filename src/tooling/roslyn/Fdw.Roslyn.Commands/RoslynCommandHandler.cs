using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Roslyn.Commands.Abstractions;
using Fdw.Roslyn.Commands.Abstractions.Results;
using Fdw.Roslyn.Commands.Logging;
using Fdw.Roslyn.Commands.Workspace.Results;
using Fdw.Workspace.Roslyn;
using Microsoft.CodeAnalysis;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Roslyn.Commands;

/// <summary>
/// Default implementation of <see cref="IRoslynCommandHandler"/>.
/// Orchestrates command execution between workspace and translators.
/// </summary>
public sealed class RoslynCommandHandler : IRoslynCommandHandler
{
    private readonly IRoslynWorkspace _workspace;
    private readonly ITranslatorRegistry _translators;
    private readonly IChangeLedger _ledger;
    private readonly ILogger<RoslynCommandHandler> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RoslynCommandHandler"/> class.
    /// </summary>
    /// <param name="workspace">The workspace to execute commands against.</param>
    /// <param name="translators">The translator registry.</param>
    /// <param name="ledger">Optional change ledger.</param>
    /// <param name="logger">Optional logger.</param>
    public RoslynCommandHandler(
        IRoslynWorkspace workspace,
        ITranslatorRegistry translators,
        IChangeLedger? ledger = null,
        ILogger<RoslynCommandHandler>? logger = null)
    {
        _workspace = workspace;
        _translators = translators;
        _ledger = ledger ?? NullChangeLedger.Instance;
        _logger = logger ?? NullLogger<RoslynCommandHandler>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<TResult>> Execute<TCommand, TResult>(
        TCommand command,
        CancellationToken cancellationToken = default)
        where TCommand : IRoslynCommand
        where TResult : IRoslynCommandResult
    {
        if (command is null)
        {
            return Failure.From(RoslynResultCodes.ByName("CommandCannotBeNull"), _logger);
        }

        var commandName = command.Name;
        CommandHandlerLog<RoslynCommandHandler>.CommandExecuting(_logger, commandName);

        // Get translator for command type
        var translatorResult = _translators.GetTranslator<TCommand, TResult>();
        if (translatorResult.IsFailure)
        {
            return translatorResult.Chain(RoslynResultCodes.ByName("TranslatorNotFound"),
                _logger, ResultDetails.Create("Message", translatorResult.FailureReason().Message)).PassUp<TResult>();
        }

        if (!translatorResult.HasSucceeded(out var translatorResultValue))
        {
            return translatorResult.PassUp<TResult>();
        }

        var translator = translatorResultValue!;

        // Get current solution from workspace
        var solution = _workspace.CurrentSolution;

        try
        {
            // Execute stateless translator
            var result = await translator.Translate(command, solution, cancellationToken).ConfigureAwait(false);

            if (!result.HasSucceeded(out var resultValue))
            {
                CommandHandlerLog<RoslynCommandHandler>.CommandFailed(_logger, commandName, result.Code?.Name, result.CurrentMessage);
                return result;
            }

            // If mutation, apply to workspace
            if (resultValue!.IsMutation && resultValue.NewSolution is not null)
            {
                _workspace.UpdateSolution(resultValue.NewSolution);
                RecordMutation(commandName, resultValue, ReasonOf(command));
                CommandHandlerLog<RoslynCommandHandler>.WorkspaceUpdated(
                    _logger, commandName, resultValue is MutationResult mutation ? mutation.ChangedFiles.Count : 0);
            }

            CommandHandlerLog<RoslynCommandHandler>.CommandExecuted(_logger, commandName);
            return result;
        }
        // A cancel of the caller's own token is returned as a cancel, not a failure (FDW-6066); the Roslyn workspace clients rethrow theirs so
        // it becomes a result here. One the caller did not ask for is a failure of the command and falls to the catch below.
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
        {
            CommandHandlerLog<RoslynCommandHandler>.CommandCancelled(_logger, ex, commandName);
            return Cancelled.From(RoslynResultCodes.ByName("CommandExecutionCancelled"), ResultDetails.Create("ErrorMessage", ex.Message)).ToResult<TResult>();
        }
#pragma warning disable CA1031 // Do not catch general exception types - handler should not throw
        catch (Exception ex)
        {
            // The exception, with its stack, is written once here; the failure's own line carries the code (FDW-9187).
            CommandHandlerLog<RoslynCommandHandler>.CommandException(_logger, ex, commandName, ex.Message);
            return Failure.From(RoslynResultCodes.ByName("CommandExecutionFailed"),
                _logger, ResultDetails.Create().With("ErrorMessage", ex.Message));
        }
#pragma warning restore CA1031
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IRoslynCommandResult>> Execute(
        IRoslynCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
        {
            return Failure.From(RoslynResultCodes.ByName("CommandCannotBeNull"), _logger);
        }

        var commandName = command.Name;
        var commandType = command.GetType();

        CommandHandlerLog<RoslynCommandHandler>.CommandExecuting(_logger, commandName);

        // Get translator for command type
        var translatorResult = _translators.GetTranslator(commandType);
        if (translatorResult.IsFailure)
        {
            return translatorResult.Chain(RoslynResultCodes.ByName("TranslatorNotFound"),
                _logger, ResultDetails.Create("Message", translatorResult.FailureReason().Message)).PassUp<IRoslynCommandResult>();
        }

        if (!translatorResult.HasSucceeded(out var translatorResultValue))
        {
            return translatorResult.PassUp<IRoslynCommandResult>();
        }

        var translator = translatorResultValue!;

        // Get current solution from workspace
        var solution = _workspace.CurrentSolution;

        // Inject the current baseline into the command when the command exposes a
        // settable BaselineSolution property. Baseline-aware commands (GetBaseline,
        // CompareToBaseline, RevertToBaseline) cannot reach the workspace themselves
        // because translators are stateless.
        InjectBaseline(command);

        // RestoreSnapshot needs its snapshot's Solution resolved from the workspace
        // by SnapshotId and stamped onto the command before the translator runs.
        var injected = InjectSnapshotSolution(command);
        if (!injected.IsSuccess)
        {
            return injected.PassUp<IRoslynCommandResult>();
        }

        // Ledger-aware commands (GetChangeLedger, WriteMigrationGuide) need the session's
        // change ledger, which the stateless translator cannot reach on its own.
        InjectLedger(command);

        try
        {
            // Execute translator
            var result = await translator.Execute(command, solution, cancellationToken).ConfigureAwait(false);

            if (!result.HasSucceeded(out var resultValue))
            {
                CommandHandlerLog<RoslynCommandHandler>.CommandFailed(_logger, commandName, result.Code?.Name, result.CurrentMessage);
                return result;
            }

            // If mutation, apply to workspace
            if (resultValue!.IsMutation && resultValue.NewSolution is not null)
            {
                _workspace.UpdateSolution(resultValue.NewSolution);
                RecordMutation(commandName, resultValue, ReasonOf(command));
                CommandHandlerLog<RoslynCommandHandler>.WorkspaceUpdated(
                    _logger, commandName, resultValue is MutationResult mutation ? mutation.ChangedFiles.Count : 0);
            }


            // The ONLY place the history is discarded, and it happens because someone asked for it by
            // name. Everything else that used to clear it — loading a solution, closing a workspace,
            // setting a baseline — had no business doing so.
            if (command is ILedgerClearingCommand)
            {
                _ledger.Clear();
                CommandHandlerLog<RoslynCommandHandler>.LedgerClearedByRequest(_logger);
            }

            // A baseline is "compare against here from now on". The ledger is "what has been done".
            // Wiping the history because someone moved the comparison point conflated two unrelated
            // things and silently destroyed the record the migration guide is built from.
            if (command is IBaselineSettingCommand)
            {
                _workspace.SetBaseline(_workspace.CurrentSolution);
                CommandHandlerLog<RoslynCommandHandler>.BaselineAdvanced(_logger);
            }

            // The translator mints a placeholder id because it cannot reach the workspace; the real
            // store happens here, and the result the caller receives is rebuilt around the real id.
            if (command is ISnapshotCreatingCommand creating)
            {
                CommandHandlerLog<RoslynCommandHandler>.CommandExecuted(_logger, commandName);
                return StoreCreatedSnapshot(creating, resultValue);
            }

            if (command is IWorkspaceCommitCommand commit)
            {
                return await ApplyPendingWorkspaceChanges(commandName, commit, cancellationToken).ConfigureAwait(false);
            }

            CommandHandlerLog<RoslynCommandHandler>.CommandExecuted(_logger, commandName);
            return result;
        }
        // A cancel of the caller's own token is returned as a cancel, not a failure (FDW-6066); the Roslyn workspace clients rethrow theirs so
        // it becomes a result here. One the caller did not ask for is a failure of the command and falls to the catch below.
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
        {
            CommandHandlerLog<RoslynCommandHandler>.CommandCancelled(_logger, ex, commandName);
            return Cancelled.From(RoslynResultCodes.ByName("CommandExecutionCancelled"), ResultDetails.Create("ErrorMessage", ex.Message)).ToResult<IRoslynCommandResult>();
        }
#pragma warning disable CA1031 // Do not catch general exception types - handler should not throw
        catch (Exception ex)
        {
            // The exception, with its stack, is written once here; the failure's own line carries the code (FDW-9187).
            CommandHandlerLog<RoslynCommandHandler>.CommandException(_logger, ex, commandName, ex.Message);
            return Failure.From(RoslynResultCodes.ByName("CommandExecutionFailed"),
                _logger, ResultDetails.Create().With("ErrorMessage", ex.Message));
        }
#pragma warning restore CA1031
    }

    private static string? ReasonOf(IRoslynCommand command) =>
        command is IReasonedCommand reasoned ? reasoned.Reason : null;

    private void RecordMutation(string commandName, IRoslynCommandResult resultValue, string? reason)
    {
        if (resultValue is MutationResult m)
        {
            var summary = string.IsNullOrWhiteSpace(reason) ? m.Summary : $"{m.Summary} — reason: {reason}";
            _ = _ledger.Record(commandName, summary, m.ChangedFiles, m.SymbolChanges, m.PathChanges);
            CommandHandlerLog<RoslynCommandHandler>.MutationRecorded(_logger, commandName, !string.IsNullOrWhiteSpace(reason));
        }
    }

    private void InjectLedger(IRoslynCommand command)
    {
        if (command is ILedgerAwareCommand ledgerAwareCommand)
        {
            ledgerAwareCommand.Ledger = _ledger;
        }
    }

    private void InjectBaseline(IRoslynCommand command)
    {
        if (command is IBaselineAwareCommand baselineAware)
        {
            baselineAware.BaselineSolution = _workspace.BaselineSolution;
        }
    }

    /// <summary>
    /// Performs the real snapshot store and returns a result carrying the real id.
    /// </summary>
    /// <remarks>
    /// Why a replacement rather than a patch: the translator cannot reach IRoslynWorkspace, so it mints a
    /// placeholder id. The previous code reached into the returned object with reflection and wrote
    /// SnapshotData.SnapshotId — a property declared <c>init</c>, i.e. deliberately immutable after
    /// construction. Reflection made that compile-time guarantee a lie, and any rename of the property
    /// silently reverted callers to a placeholder id that resolves to no snapshot. Building the result
    /// the caller receives is the same shape the commit path already uses.
    /// </remarks>
    [ReturnsResultCodes(21013, 91001)]
    private Result<IRoslynCommandResult> StoreCreatedSnapshot(
        ISnapshotCreatingCommand command,
        IRoslynCommandResult? resultValue)
    {
        if (string.IsNullOrWhiteSpace(command.SnapshotName))
        {
            return Failure.From(RoslynResultCodes.ByName("SnapshotNameRequired"), _logger);
        }

        var realId = _workspace.CreateSnapshot(command.SnapshotName, command.SnapshotDescription);

        // The translator's own counts are the ones taken against the solution it saw, so they are kept;
        // only the id it could not know is replaced.
        if ((resultValue as MutationResult<SnapshotData>)?.Data is not { } placeholder)
        {
            return Failure.From(RoslynResultCodes.ByName("CommandExecutionFailed"), _logger, ResultDetails.Create("ErrorMessage", "the snapshot translator returned no snapshot data"));
        }

        return Result<IRoslynCommandResult>.Succeeded(new MutationResult<SnapshotData>(
                $"Created snapshot '{command.SnapshotName}'",
                _workspace.CurrentSolution,
                new SnapshotData
                {
                    SnapshotId = realId,
                    Name = command.SnapshotName,
                    Description = command.SnapshotDescription,
                    ProjectCount = placeholder.ProjectCount,
                    DocumentCount = placeholder.DocumentCount,
                    Restored = false,
                }));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IRoslynCommandResult>> ApplyPendingWorkspaceChanges(
        string commandName, IWorkspaceCommitCommand command, CancellationToken cancellationToken)
    {
        var deleteRemovedFiles = command.DeleteRemovedFiles;

        var pending = _workspace.GetChangesFromBaseline().Count;
        CommandHandlerLog<RoslynCommandHandler>.ApplyingWorkspaceChanges(_logger, pending, deleteRemovedFiles);

        var applyResult = await _workspace.ApplyChanges(deleteRemovedFiles, cancellationToken).ConfigureAwait(false);
        if (!applyResult.HasSucceeded(out var apply))
        {
            CommandHandlerLog<RoslynCommandHandler>.CommandFailed(_logger, commandName, applyResult.Code?.Name, applyResult.CurrentMessage);
            return applyResult.PassUp<IRoslynCommandResult>();
        }

        var written = apply ?? [];

        if (written.Count > 0)
        {
            CommandHandlerLog<RoslynCommandHandler>.WorkspaceChangesWritten(_logger, written.Count);
        }
        else if (pending == 0)
        {
            CommandHandlerLog<RoslynCommandHandler>.NothingPendingToWrite(_logger);
        }
        else
        {
            CommandHandlerLog<RoslynCommandHandler>.PendingChangesVanished(_logger, pending);
        }

        CommandHandlerLog<RoslynCommandHandler>.CommandExecuted(_logger, commandName);
        return Result<IRoslynCommandResult>.Succeeded(new QueryResult<IReadOnlyList<string>>($"Wrote {written.Count} file(s) to disk", written));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result InjectSnapshotSolution(IRoslynCommand command)
    {
        // A command without a snapshot id is refused by its own translator.
        if (command is not ISnapshotRestoringCommand restoring || string.IsNullOrWhiteSpace(restoring.SnapshotId)) return Result.Succeeded();

        var lookup = _workspace.RestoreSnapshot(restoring.SnapshotId);
        if (!lookup.HasSucceeded(out var lookupValue))
        {
            return lookup.PassUp();
        }

        restoring.SnapshotSolution = lookupValue;
        return Result.Succeeded();
    }
}
