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

[TypeOption(typeof(SqlNavigationTranslators), "GetDependencies", RestrictToCurrentCompilation = true)]
public sealed class GetDependenciesTranslator : SqlCommandTranslatorBase<GetDependenciesCommand, QueryResult<string>>
{
    public GetDependenciesTranslator() : base("GetDependencies", "Stub. Full implementation pending.") { }

    [ReturnsResultCodes(90005)]
    public override Task<Result<QueryResult<string>>> Translate(GetDependenciesCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default)
    {
        var logger = NullLogger<GetDependenciesTranslator>.Instance;
        GetDependenciesTranslatorLog<GetDependenciesTranslator>.Translating(logger, nameof(GetDependenciesCommand));
        return Task.FromResult<Result<QueryResult<string>>>(
            Failure.From(GetDependenciesTranslatorLog<GetDependenciesTranslator>.NotYetImplemented(logger, nameof(GetDependenciesCommand))));
    }
}
