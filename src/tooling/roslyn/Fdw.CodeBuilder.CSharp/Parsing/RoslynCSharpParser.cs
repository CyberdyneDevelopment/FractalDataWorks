using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.CodeBuilder.Abstractions;
using Fdw.CodeBuilder.CSharp.Results;
using Fdw.Results;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.CodeBuilder.CSharp.Parsing;

/// <summary>
/// Roslyn-based parser for C# code.
/// </summary>
public sealed class RoslynCSharpParser : ICodeParser
{
    private readonly ILogger<RoslynCSharpParser> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RoslynCSharpParser"/> class.
    /// </summary>
    /// <param name="logger">Optional logger the failures of a parse are written to.</param>
    public RoslynCSharpParser(ILogger<RoslynCSharpParser>? logger = null)
    {
        _logger = logger ?? NullLogger<RoslynCSharpParser>.Instance;
    }

    /// <inheritdoc/>
    public string Language => "csharp";

    /// <inheritdoc/>
    public async Task<IGenericResult<ISyntaxTree>> Parse(
        string sourceCode,
        string? filePath = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(sourceCode))
        {
            return GenericResult<ISyntaxTree>.Failure(CodeBuilderCSharpResultCodes.ByName("SourceCodeRequired"), _logger);
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            return await Task.Run(() =>
            {
                // Parse the source code using Roslyn
                var options = CSharpParseOptions.Default
                    .WithLanguageVersion(LanguageVersion.Latest)
                    .WithDocumentationMode(DocumentationMode.Parse);

                var syntaxTree = CSharpSyntaxTree.ParseText(
                    sourceCode,
                    options,
                    filePath ?? string.Empty,
                    cancellationToken: cancellationToken);

                var roslynTree = new RoslynSyntaxTree(syntaxTree, sourceCode, Language);
                return GenericResult<ISyntaxTree>.Success(roslynTree);
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex)
        {
            return GenericResult<ISyntaxTree>.Failure(
                CodeBuilderCSharpResultCodes.ByName("ParseCancelled"), _logger,
                ResultDetails.Create().With("ErrorMessage", ex.Message));
        }
        catch (Exception ex)
        {
            return GenericResult<ISyntaxTree>.Failure(
                CodeBuilderCSharpResultCodes.ByName("ParseFailed"), _logger,
                ResultDetails.Create().With("ErrorMessage", ex.Message));
        }
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Validate(
        string sourceCode,
        CancellationToken cancellationToken = default)
    {
        var parseResult = await Parse(sourceCode, null, cancellationToken).ConfigureAwait(false);

        if (parseResult.IsFailure)
        {
            return parseResult;
        }

        if (parseResult.Value!.HasErrors)
        {
            var errorCount = 0;
            foreach (var _ in parseResult.Value.GetErrors())
            {
                errorCount++;
            }
            return GenericResult.Failure(
                CodeBuilderCSharpResultCodes.ByName("SyntaxErrors"), _logger,
                ResultDetails.Create().With("ErrorCount", errorCount));
        }

        return GenericResult.Success();
    }
}
