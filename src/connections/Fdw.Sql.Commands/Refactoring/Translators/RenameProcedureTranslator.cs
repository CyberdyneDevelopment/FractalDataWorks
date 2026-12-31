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

[TypeOption(typeof(SqlRefactoringTranslators), "RenameProcedure", RestrictToCurrentCompilation = true)]
public sealed class RenameProcedureTranslator : SqlCommandTranslatorBase<RenameProcedureCommand, QueryResult<string>>
{
    public RenameProcedureTranslator() : base("RenameProcedure", "Stub. Full implementation pending.") { }

    [ReturnsResultCodes(90005)]
    public override Task<Result<QueryResult<string>>> Translate(RenameProcedureCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default)
    {
        var logger = NullLogger<RenameProcedureTranslator>.Instance;
        RenameProcedureTranslatorLog<RenameProcedureTranslator>.Translating(logger, nameof(RenameProcedureCommand));
        return Task.FromResult<Result<QueryResult<string>>>(
            Failure.From(RenameProcedureTranslatorLog<RenameProcedureTranslator>.NotYetImplemented(logger, nameof(RenameProcedureCommand))));
    }
}
