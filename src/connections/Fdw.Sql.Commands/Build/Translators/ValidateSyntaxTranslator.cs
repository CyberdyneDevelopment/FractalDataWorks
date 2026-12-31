using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Sql.Commands.Abstractions;
using Fdw.Sql.Commands.Abstractions.Results;
using Fdw.Sql.Commands.Build.Commands;
using Fdw.Sql.Commands.Logging;
using Fdw.Sql.Workspace;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Sql.Commands.Build.Translators;

[TypeOption(typeof(SqlBuildTranslators), "ValidateSyntax", RestrictToCurrentCompilation = true)]
public sealed class ValidateSyntaxTranslator : SqlCommandTranslatorBase<ValidateSyntaxCommand, QueryResult<string>>
{
    public ValidateSyntaxTranslator() : base("ValidateSyntax", "Stub. Full implementation pending.") { }

    [ReturnsResultCodes(90005)]
    public override Task<Result<QueryResult<string>>> Translate(ValidateSyntaxCommand command, ISqlWorkspace workspace, CancellationToken cancellationToken = default)
    {
        var logger = NullLogger<ValidateSyntaxTranslator>.Instance;
        ValidateSyntaxTranslatorLog<ValidateSyntaxTranslator>.Translating(logger, nameof(ValidateSyntaxCommand));
        return Task.FromResult<Result<QueryResult<string>>>(
            Failure.From(ValidateSyntaxTranslatorLog<ValidateSyntaxTranslator>.NotYetImplemented(logger, nameof(ValidateSyntaxCommand))));
    }
}
