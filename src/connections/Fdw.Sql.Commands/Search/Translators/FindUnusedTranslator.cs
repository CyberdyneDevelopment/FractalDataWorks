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

[TypeOption(typeof(SqlSearchTranslators), "FindUnused", RestrictToCurrentCompilation = true)]
public sealed class FindUnusedTranslator : SqlCommandTranslatorBase<FindUnusedCommand, QueryResult<string>>
{
    public FindUnusedTranslator() : base("FindUnused", "Stub. Full implementation pending.") { }

    [ReturnsResultCodes(90005)]
    public override Task<Result<QueryResult<string>>> Translate(FindUnusedCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default)
    {
        var logger = NullLogger<FindUnusedTranslator>.Instance;
        FindUnusedTranslatorLog<FindUnusedTranslator>.Translating(logger, nameof(FindUnusedCommand));
        return Task.FromResult<Result<QueryResult<string>>>(
            Failure.From(FindUnusedTranslatorLog<FindUnusedTranslator>.NotYetImplemented(logger, nameof(FindUnusedCommand))));
    }
}
