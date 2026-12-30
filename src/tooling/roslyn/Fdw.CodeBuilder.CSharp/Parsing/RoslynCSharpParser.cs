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
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public async Task<Result<ISyntaxTree>> Parse(
        string sourceCode,
        string? filePath = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(sourceCode))
        {
            return Failure.From(CodeBuilderCSharpResultCodes.ByName("SourceCodeRequired"), _logger);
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
                return Result<ISyntaxTree>.Succeeded(roslynTree);
            }, cancellationToken).ConfigureAwait(false);
        }
        // A cancel of the caller's own token is returned as a cancel, not a failure (FDW-6066); one the caller did not ask for falls to the
        // catch below as a failed parse.
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
        {
            return Cancelled.From(CodeBuilderCSharpResultCodes.ByName("ParseCancelled"), ResultDetails.Create().With("ErrorMessage", ex.Message)).ToResult<ISyntaxTree>();
        }
        catch (Exception ex)
        {
            return Failure.From(CodeBuilderCSharpResultCodes.ByName("ParseFailed"), _logger, ResultDetails.Create().With("ErrorMessage", ex.Message));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public async Task<Result> Validate(
        string sourceCode,
        CancellationToken cancellationToken = default)
    {
        var parseResult = await Parse(sourceCode, null, cancellationToken).ConfigureAwait(false);

        if (!parseResult.HasSucceeded(out var parse))
        {
            return parseResult.PassUp();
        }

        if (parse!.HasErrors)
        {
            var errorCount = 0;
            foreach (var _ in parse.GetErrors())
            {
                errorCount++;
            }
            return Failure.From(CodeBuilderCSharpResultCodes.ByName("SyntaxErrors"), _logger, ResultDetails.Create().With("ErrorCount", errorCount));
        }

        return Result.Succeeded();
    }
}
