using System.Collections.Generic;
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

[TypeOption(typeof(SqlWorkspaceTranslators), "ApplyWorkspaceChanges", RestrictToCurrentCompilation = true)]
public sealed class ApplyWorkspaceChangesTranslator : SqlCommandTranslatorBase<ApplyWorkspaceChangesCommand, QueryResult<IReadOnlyList<string>>>
{
    public ApplyWorkspaceChangesTranslator() : base("ApplyWorkspaceChanges", "Writes pending edits to disk.") { }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<QueryResult<IReadOnlyList<string>>>> Translate(
        ApplyWorkspaceChangesCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default)
    {
        var logger = NullLogger<ApplyWorkspaceChangesTranslator>.Instance;
        ApplyWorkspaceChangesTranslatorLog<ApplyWorkspaceChangesTranslator>.Translating(logger);

        var applied = await workspace.ApplyChanges(cancellationToken).ConfigureAwait(false);
        if (!applied.HasSucceeded(out var appliedValue))
            return applied.Caused(ApplyWorkspaceChangesTranslatorLog<ApplyWorkspaceChangesTranslator>.ApplyFailed(logger, applied.IsFailure ? applied.FailureReason().Message : applied.CurrentMessage ?? string.Empty)).WithoutValue()
                .PassUp<QueryResult<IReadOnlyList<string>>>();
        var paths = appliedValue ?? [];
        ApplyWorkspaceChangesTranslatorLog<ApplyWorkspaceChangesTranslator>.ChangesApplied(logger, paths.Count);
        return Result<QueryResult<IReadOnlyList<string>>>.Succeeded(new QueryResult<IReadOnlyList<string>>($"Wrote {paths.Count} script(s) to disk", paths));
    }
}
