using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Sql.Commands.Abstractions;
using Fdw.Sql.Commands.Abstractions.Results;
using Fdw.Sql.Commands.Search.Commands;
using Fdw.Sql.Commands.Logging;
using Fdw.Sql.Workspace;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Sql.Commands.Search.Translators;

[TypeOption(typeof(SqlSearchTranslators), "FindLargeObjects", RestrictToCurrentCompilation = true)]
public sealed class FindLargeObjectsTranslator : SqlCommandTranslatorBase<FindLargeObjectsCommand, QueryResult<string>>
{
    public FindLargeObjectsTranslator() : base("FindLargeObjects", "Stub. Full implementation pending.") { }

    [ReturnsResultCodes(90005)]
    public override Task<Result<QueryResult<string>>> Translate(FindLargeObjectsCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default)
    {
        var logger = NullLogger<FindLargeObjectsTranslator>.Instance;
        FindLargeObjectsTranslatorLog<FindLargeObjectsTranslator>.Translating(logger, nameof(FindLargeObjectsCommand));
        return Task.FromResult<Result<QueryResult<string>>>(
            Failure.From(FindLargeObjectsTranslatorLog<FindLargeObjectsTranslator>.NotYetImplemented(logger, nameof(FindLargeObjectsCommand))));
    }
}
