using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Sql.Commands.Abstractions;
using Fdw.Sql.Commands.Abstractions.Results;
using Fdw.Sql.Commands.Logging;
using Fdw.Sql.Commands.Workspace.Commands;
using Fdw.Sql.Workspace;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Sql.Commands.Workspace.Translators;

[TypeOption(typeof(SqlWorkspaceTranslators), "RestoreSnapshot", RestrictToCurrentCompilation = true)]
public sealed class RestoreSnapshotTranslator : SqlCommandTranslatorBase<RestoreSnapshotCommand, MutationResult>
{
    public RestoreSnapshotTranslator() : base("RestoreSnapshot", "Restores a snapshot via the workspace.") { }

    [ReturnsResultCodes(70001)]
    [ReturnsResultCodeRange(20000, 49999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override Task<Result<MutationResult>> Translate(
        RestoreSnapshotCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default)
    {
        var logger = NullLogger<RestoreSnapshotTranslator>.Instance;
        RestoreSnapshotTranslatorLog<RestoreSnapshotTranslator>.Translating(logger, command.SnapshotId ?? string.Empty);

        if (string.IsNullOrWhiteSpace(command.SnapshotId))
            return Task.FromResult<Result<MutationResult>>(
                Failure.From(RestoreSnapshotTranslatorLog<RestoreSnapshotTranslator>.SnapshotIdRequired(logger)));

        var restored = workspace.RestoreSnapshot(command.SnapshotId);
        if (!restored.HasSucceeded(out _))
            return Task.FromResult(
                restored.Caused(RestoreSnapshotTranslatorLog<RestoreSnapshotTranslator>.RestoreFailed(logger, command.SnapshotId, restored.IsFailure ? restored.FailureReason().Message : restored.CurrentMessage ?? string.Empty)).WithoutValue()
                .PassUp<MutationResult>());

        RestoreSnapshotTranslatorLog<RestoreSnapshotTranslator>.SnapshotRestored(logger, command.SnapshotId);
        return Task.FromResult<Result<MutationResult>>(
            Result<MutationResult>.Succeeded(new MutationResult($"Restored snapshot '{command.SnapshotId}'", workspace.ScriptPaths)));
    }
}
