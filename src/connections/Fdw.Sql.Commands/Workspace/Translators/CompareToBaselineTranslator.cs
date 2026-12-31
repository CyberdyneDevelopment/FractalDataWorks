using System;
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

[TypeOption(typeof(SqlWorkspaceTranslators), "CompareToBaseline", RestrictToCurrentCompilation = true)]
public sealed class CompareToBaselineTranslator : SqlCommandTranslatorBase<CompareToBaselineCommand, QueryResult<ComparisonInfo>>
{
    public CompareToBaselineTranslator() : base("CompareToBaseline", "Diffs current vs baseline.") { }

    [ReturnsResultCodes]
    public override Task<Result<QueryResult<ComparisonInfo>>> Translate(
        CompareToBaselineCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default)
    {
        var logger = NullLogger<CompareToBaselineTranslator>.Instance;
        CompareToBaselineTranslatorLog<CompareToBaselineTranslator>.Translating(logger);

        var hasBaseline = workspace.BaselineModel is not null;
        CompareToBaselineTranslatorLog<CompareToBaselineTranslator>.BaselineState(logger, hasBaseline);

        if (!hasBaseline)
        {
            CompareToBaselineTranslatorLog<CompareToBaselineTranslator>.NoBaselineSet(logger);
            return Task.FromResult<Result<QueryResult<ComparisonInfo>>>(
                Result<QueryResult<ComparisonInfo>>.Succeeded(new QueryResult<ComparisonInfo>("No baseline set", new ComparisonInfo { HasBaseline = false })));
        }

        // Real diff is per-script text compare, which lives in SqlWorkspace.
        // Stub: just report the script count for now.
        var info = new ComparisonInfo { HasBaseline = true, ChangeCount = 0 };
        CompareToBaselineTranslatorLog<CompareToBaselineTranslator>.DiffNotYetComputed(logger);
        return Task.FromResult<Result<QueryResult<ComparisonInfo>>>(
            Result<QueryResult<ComparisonInfo>>.Succeeded(new QueryResult<ComparisonInfo>("Diff not yet computed", info)));
    }
}
