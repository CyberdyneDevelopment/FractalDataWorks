using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Sql.Commands.Abstractions;
using Fdw.Sql.Commands.Abstractions.Results;
using Fdw.Sql.Commands.Generation.Commands;
using Fdw.Sql.Commands.Logging;
using Fdw.Sql.Workspace;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Sql.Commands.Generation.Translators;

[TypeOption(typeof(SqlGenerationTranslators), "GenerateFunction", RestrictToCurrentCompilation = true)]
public sealed class GenerateFunctionTranslator : SqlCommandTranslatorBase<GenerateFunctionCommand, QueryResult<string>>
{
    public GenerateFunctionTranslator() : base("GenerateFunction", "Stub. Full implementation pending.") { }

    [ReturnsResultCodes(90005)]
    public override Task<Result<QueryResult<string>>> Translate(GenerateFunctionCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default)
    {
        var logger = NullLogger<GenerateFunctionTranslator>.Instance;
        GenerateFunctionTranslatorLog<GenerateFunctionTranslator>.Translating(logger, nameof(GenerateFunctionCommand));
        return Task.FromResult<Result<QueryResult<string>>>(
            Failure.From(GenerateFunctionTranslatorLog<GenerateFunctionTranslator>.NotYetImplemented(logger, nameof(GenerateFunctionCommand))));
    }
}
