using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Sql.Commands.Abstractions;
using Fdw.Sql.Commands.Abstractions.Results;
using Fdw.Sql.Commands.Refactoring.Commands;
using Fdw.Sql.Commands.Logging;
using Fdw.Sql.Workspace;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Sql.Commands.Refactoring.Translators;

[TypeOption(typeof(SqlRefactoringTranslators), "RenameFunction", RestrictToCurrentCompilation = true)]
public sealed class RenameFunctionTranslator : SqlCommandTranslatorBase<RenameFunctionCommand, QueryResult<string>>
{
    public RenameFunctionTranslator() : base("RenameFunction", "Stub. Full implementation pending.") { }

    [ReturnsResultCodes(90005)]
    public override Task<Result<QueryResult<string>>> Translate(RenameFunctionCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default)
    {
        var logger = NullLogger<RenameFunctionTranslator>.Instance;
        RenameFunctionTranslatorLog<RenameFunctionTranslator>.Translating(logger, nameof(RenameFunctionCommand));
        return Task.FromResult<Result<QueryResult<string>>>(
            Failure.From(RenameFunctionTranslatorLog<RenameFunctionTranslator>.NotYetImplemented(logger, nameof(RenameFunctionCommand))));
    }
}
