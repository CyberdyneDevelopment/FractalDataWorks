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
/// Translator for FindDeclaration command.
/// </summary>
[TypeOption(typeof(RoslynCommandTranslators), "FindDeclarationTranslator")]
public sealed class FindDeclarationTranslator : RoslynCommandTranslatorBase<FindDeclarationCommand, QueryResult<IReadOnlyList<SymbolLocationInfo>>>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FindDeclarationTranslator"/> class.
    /// </summary>
    public FindDeclarationTranslator()
        : base("FindDeclarationTranslator", "Translates FindDeclaration command to find symbol declarations")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(31001, 31003, 31010, 91003, 91009)]
    public override async Task<Result<QueryResult<IReadOnlyList<SymbolLocationInfo>>>> Translate(
        FindDeclarationCommand command,
        Solution solution,
        CancellationToken cancellationToken = default)
    {
        FindDeclarationTranslatorLog<RoslynCommandTranslatorBase>.Finding(Logger, command.FilePath, command.Line, command.Column);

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

        var declarations = symbol.DeclaringSyntaxReferences
            .Select(r => r.GetSyntax(cancellationToken).GetLocation().GetLineSpan())
            .Select(ls => new SymbolLocationInfo
            {
                FilePath = ls.Path ?? string.Empty,
                Line = ls.StartLinePosition.Line + 1,
                Column = ls.StartLinePosition.Character + 1
            })
            .ToList();

        if (declarations.Count == 0)
        {
            return Failure.From(RoslynResultCodes.ByName("NoDeclarationFound"), Logger,
                ResultDetails.Create().With("SymbolName", symbol.Name));
        }

        var result = new QueryResult<IReadOnlyList<SymbolLocationInfo>>(
            $"Found {declarations.Count} declaration(s) for '{symbol.Name}'",
            declarations);

        FindDeclarationTranslatorLog<RoslynCommandTranslatorBase>.Found(Logger, symbol.Name, declarations.Count);

        return Result<QueryResult<IReadOnlyList<SymbolLocationInfo>>>.Succeeded(result);
    }
}
