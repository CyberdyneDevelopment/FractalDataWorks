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

[TypeOption(typeof(SqlGenerationTranslators), "GenerateView", RestrictToCurrentCompilation = true)]
public sealed class GenerateViewTranslator : SqlCommandTranslatorBase<GenerateViewCommand, QueryResult<string>>
{
    public GenerateViewTranslator() : base("GenerateView", "Stub. Full implementation pending.") { }

    [ReturnsResultCodes(90005)]
    public override Task<Result<QueryResult<string>>> Translate(GenerateViewCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default)
    {
        var logger = NullLogger<GenerateViewTranslator>.Instance;
        GenerateViewTranslatorLog<GenerateViewTranslator>.Translating(logger, nameof(GenerateViewCommand));
        return Task.FromResult<Result<QueryResult<string>>>(
            Failure.From(GenerateViewTranslatorLog<GenerateViewTranslator>.NotYetImplemented(logger, nameof(GenerateViewCommand))));
    }
}
