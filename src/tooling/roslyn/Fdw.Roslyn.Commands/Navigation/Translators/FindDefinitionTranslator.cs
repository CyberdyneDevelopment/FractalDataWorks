using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Roslyn.Commands.Abstractions;
using Fdw.Roslyn.Commands.Abstractions.Results;
using Fdw.Roslyn.Commands.Logging;
using Fdw.Roslyn.Commands.Navigation.Commands;
using Fdw.Roslyn.Commands.Navigation.Results;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Fdw.Roslyn.Commands.Symbols;

namespace Fdw.Roslyn.Commands.Navigation.Translators;

/// <summary>
/// Translator for FindDefinition command.
/// </summary>
[TypeOption(typeof(RoslynCommandTranslators), "FindDefinitionTranslator")]
public sealed class FindDefinitionTranslator : RoslynCommandTranslatorBase<FindDefinitionCommand, QueryResult<IReadOnlyList<SymbolLocationInfo>>>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FindDefinitionTranslator"/> class.
    /// </summary>
    public FindDefinitionTranslator()
        : base("FindDefinitionTranslator", "Translates FindDefinition command to navigate to symbol definitions")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(31001, 31008, 31010, 91003, 91009)]
    public override async Task<Result<QueryResult<IReadOnlyList<SymbolLocationInfo>>>> Translate(
        FindDefinitionCommand command,
        Solution solution,
        CancellationToken cancellationToken = default)
    {
        FindDefinitionTranslatorLog<RoslynCommandTranslatorBase>.Finding(Logger, command.FilePath, command.Line, command.Column);

        var documentId = solution.GetDocumentIdsWithFilePath(command.FilePath).FirstOrDefault();
        if (documentId is null)
        {
            return Failure.From(RoslynResultCodes.ByName("DocumentNotFound"), Logger,
                ResultDetails.Create().With("FilePath", command.FilePath));
        }

        var document = solution.GetDocument(documentId);
        if (document is null)
        {
            return Failure.From(RoslynResultCodes.ByName("FailedToLoadDocument"), Logger);
        }

        var semanticModel = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        var syntaxRoot = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);

        if (semanticModel is null || syntaxRoot is null)
        {
            return Failure.From(RoslynResultCodes.ByName("FailedToAnalyzeDocument"), Logger);
        }

        var position = text.Lines.GetPosition(new LinePosition(command.Line - 1, command.Column - 1));
        var token = syntaxRoot.FindToken(position);
        var symbol = TokenSymbols.Resolve(semanticModel, token, cancellationToken);

        if (symbol is null)
        {
            return Failure.From(RoslynResultCodes.ByName("NoSymbolFoundAtLineColumn"),
                Logger, ResultDetails.Create().With("Line", command.Line).With("Column", command.Column));
        }

        var definitions = symbol.Locations
            .Where(l => l.IsInSource)
            .Select(l => l.GetLineSpan())
            .Select(ls => new SymbolLocationInfo
            {
                FilePath = ls.Path ?? string.Empty,
                Line = ls.StartLinePosition.Line + 1,
                Column = ls.StartLinePosition.Character + 1
            })
            .ToList();

        if (definitions.Count == 0)
        {
            return Failure.From(RoslynResultCodes.ByName("NoSourceDefinitionFound"), Logger,
                ResultDetails.Create().With("SymbolName", symbol.Name));
        }

        var result = new QueryResult<IReadOnlyList<SymbolLocationInfo>>(
            $"Found {definitions.Count} definition(s) for '{symbol.Name}'",
            definitions);

        FindDefinitionTranslatorLog<RoslynCommandTranslatorBase>.Found(Logger, symbol.Name, definitions.Count);

        return Result<QueryResult<IReadOnlyList<SymbolLocationInfo>>>.Succeeded(result);
    }
}
