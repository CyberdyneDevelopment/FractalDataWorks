using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Sql.Commands.Abstractions;
using Fdw.Sql.Commands.Abstractions.Results;
using Fdw.Sql.Commands.Analysis.Commands;
using Fdw.Sql.Commands.Logging;
using Fdw.Sql.Workspace;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Sql.Commands.Analysis.Translators;

[TypeOption(typeof(SqlAnalysisTranslators), "GetParseErrors", RestrictToCurrentCompilation = true)]
public sealed class GetParseErrorsTranslator : SqlCommandTranslatorBase<GetParseErrorsCommand, QueryResult<string>>
{
    public GetParseErrorsTranslator() : base("GetParseErrors", "Stub. Full implementation pending.") { }

    [ReturnsResultCodes(90005)]
    public override Task<Result<QueryResult<string>>> Translate(GetParseErrorsCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default)
    {
        var logger = NullLogger<GetParseErrorsTranslator>.Instance;
        GetParseErrorsTranslatorLog<GetParseErrorsTranslator>.Translating(logger, nameof(GetParseErrorsCommand));
        return Task.FromResult<Result<QueryResult<string>>>(
            Failure.From(GetParseErrorsTranslatorLog<GetParseErrorsTranslator>.NotYetImplemented(logger, nameof(GetParseErrorsCommand))));
    }
}
