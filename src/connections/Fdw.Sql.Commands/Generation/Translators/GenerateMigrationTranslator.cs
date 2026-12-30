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

[TypeOption(typeof(SqlGenerationTranslators), "GenerateMigration", RestrictToCurrentCompilation = true)]
public sealed class GenerateMigrationTranslator : SqlCommandTranslatorBase<GenerateMigrationCommand, QueryResult<string>>
{
    public GenerateMigrationTranslator() : base("GenerateMigration", "Stub. Full implementation pending.") { }

    [ReturnsResultCodes(90005)]
    public override Task<Result<QueryResult<string>>> Translate(GenerateMigrationCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default)
    {
        var logger = NullLogger<GenerateMigrationTranslator>.Instance;
        GenerateMigrationTranslatorLog<GenerateMigrationTranslator>.Translating(logger, nameof(GenerateMigrationCommand));
        return Task.FromResult<Result<QueryResult<string>>>(
            Failure.From(GenerateMigrationTranslatorLog<GenerateMigrationTranslator>.NotYetImplemented(logger, nameof(GenerateMigrationCommand))));
    }
}
