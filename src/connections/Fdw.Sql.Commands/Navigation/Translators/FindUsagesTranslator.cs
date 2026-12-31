using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Sql.Commands.Abstractions;
using Fdw.Sql.Commands.Abstractions.Results;
using Fdw.Sql.Commands.Navigation.Commands;
using Fdw.Sql.Commands.Logging;
using Fdw.Sql.Workspace;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Sql.Commands.Navigation.Translators;

[TypeOption(typeof(SqlNavigationTranslators), "FindUsages", RestrictToCurrentCompilation = true)]
public sealed class FindUsagesTranslator : SqlCommandTranslatorBase<FindUsagesCommand, QueryResult<string>>
{
    public FindUsagesTranslator() : base("FindUsages", "Stub. Full implementation pending.") { }

    [ReturnsResultCodes(90005)]
    public override Task<Result<QueryResult<string>>> Translate(FindUsagesCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default)
    {
        var logger = NullLogger<FindUsagesTranslator>.Instance;
        FindUsagesTranslatorLog<FindUsagesTranslator>.Translating(logger, nameof(FindUsagesCommand));
        return Task.FromResult<Result<QueryResult<string>>>(
            Failure.From(FindUsagesTranslatorLog<FindUsagesTranslator>.NotYetImplemented(logger, nameof(FindUsagesCommand))));
    }
}
