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

[TypeOption(typeof(SqlSearchTranslators), "FindDuplicates", RestrictToCurrentCompilation = true)]
public sealed class FindDuplicatesTranslator : SqlCommandTranslatorBase<FindDuplicatesCommand, QueryResult<string>>
{
    public FindDuplicatesTranslator() : base("FindDuplicates", "Stub. Full implementation pending.") { }

    [ReturnsResultCodes(90005)]
    public override Task<Result<QueryResult<string>>> Translate(FindDuplicatesCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default)
    {
        var logger = NullLogger<FindDuplicatesTranslator>.Instance;
        FindDuplicatesTranslatorLog<FindDuplicatesTranslator>.Translating(logger, nameof(FindDuplicatesCommand));
        return Task.FromResult<Result<QueryResult<string>>>(
            Failure.From(FindDuplicatesTranslatorLog<FindDuplicatesTranslator>.NotYetImplemented(logger, nameof(FindDuplicatesCommand))));
    }
}
