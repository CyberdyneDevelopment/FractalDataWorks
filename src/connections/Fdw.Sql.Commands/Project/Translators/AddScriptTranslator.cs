using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Sql.Commands.Abstractions;
using Fdw.Sql.Commands.Abstractions.Results;
using Fdw.Sql.Commands.Logging;
using Fdw.Sql.Commands.Project.Commands;
using Fdw.Sql.Workspace;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Sql.Commands.Project.Translators;

[TypeOption(typeof(SqlProjectTranslators), "AddScript", RestrictToCurrentCompilation = true)]
public sealed class AddScriptTranslator : SqlCommandTranslatorBase<AddScriptCommand, MutationResult>
{
    public AddScriptTranslator() : base("AddScript", "Adds a script to the workspace in memory.") { }

    [ReturnsResultCodes(21001)]
    public override Task<Result<MutationResult>> Translate(
        AddScriptCommand command,
        ISqlWorkspace workspace,
        CancellationToken cancellationToken = default)
    {
        var logger = NullLogger<AddScriptTranslator>.Instance;
        AddScriptTranslatorLog<AddScriptTranslator>.Translating(logger, command.FilePath ?? string.Empty);

        if (string.IsNullOrWhiteSpace(command.FilePath))
            return Task.FromResult<Result<MutationResult>>(
                Failure.From(AddScriptTranslatorLog<AddScriptTranslator>.FilePathRequired(logger)));

        workspace.UpdateScript(command.FilePath, command.Content ?? string.Empty);
        AddScriptTranslatorLog<AddScriptTranslator>.ScriptAdded(logger, command.FilePath);
        return Task.FromResult<Result<MutationResult>>(
            Result<MutationResult>.Succeeded(new MutationResult($"Added script '{command.FilePath}'", new List<string> { command.FilePath })));
    }
}
