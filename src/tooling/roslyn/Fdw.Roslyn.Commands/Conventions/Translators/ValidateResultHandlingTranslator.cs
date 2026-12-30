using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Roslyn.Commands.Abstractions;
using Fdw.Roslyn.Commands.Abstractions.Results;
using Fdw.Roslyn.Commands.Conventions.Commands;
using Fdw.Roslyn.Commands.Conventions.Results;
using Fdw.Roslyn.Commands.Logging;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.Roslyn.Commands.Conventions.Translators;

/// <summary>
/// Translator for <see cref="ValidateResultHandlingCommand"/>.
/// Finds calls of methods that answer a result (<c>Result</c>, <c>Result&lt;T&gt;</c>, <c>Unsuccessful</c>) and discard it: the call,
/// awaited or not, is a statement of its own, or is assigned to <c>_</c>.
/// </summary>
[TypeOption(typeof(RoslynCommandTranslators), "ValidateResultHandling")]
public sealed class ValidateResultHandlingTranslator
    : RoslynCommandTranslatorBase<ValidateResultHandlingCommand, QueryResult<ResultHandlingValidationData>>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ValidateResultHandlingTranslator"/> class.
    /// </summary>
    public ValidateResultHandlingTranslator()
        : base("ValidateResultHandlingTranslator", "Audits the calls that answer a result for discarded ones")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public override async Task<Result<QueryResult<ResultHandlingValidationData>>> Translate(
        ValidateResultHandlingCommand command,
        Solution solution,
        CancellationToken cancellationToken = default)
    {
        ValidateResultHandlingTranslatorLog<RoslynCommandTranslatorBase>.Scanning(Logger, command.ProjectFilter ?? RoslynReportPlaceholders.All);

        var issues = new List<ResultHandlingIssue>();

        foreach (var project in solution.Projects)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!string.IsNullOrEmpty(command.ProjectFilter)
                && !project.Name.Contains(command.ProjectFilter, StringComparison.OrdinalIgnoreCase))
                continue;

            // Per-project try: projects with unresolvable analyzer references cause Roslyn
            // to throw when materializing the compilation; skip them rather than abort.
#pragma warning disable CA1031 // Per-project failures are tolerated; goal is best-effort scan
#pragma warning disable FDW014 // Exception is recorded as a per-project issue (see catch below) rather than aborting the scan with Failure; this is the deliberate best-effort pattern.
            try
            {
                var compilation = await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);
                if (compilation is null) continue;

                foreach (var (document, documentPath) in SourceDocuments.Of(project.Documents))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var syntaxRoot = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
                    if (syntaxRoot is null) continue;
                    var semanticModel = compilation.GetSemanticModel(syntaxRoot.SyntaxTree);

                    foreach (var invocation in syntaxRoot.DescendantNodes().OfType<InvocationExpressionSyntax>())
                    {
                        if (semanticModel.GetSymbolInfo(invocation, cancellationToken).Symbol is not IMethodSymbol methodSymbol)
                            continue;

                        if (!ResultUnionReturns.AnswersResult(methodSymbol)) continue;

                        // Discarded if the invocation, with its await, is the entire statement (no receiver of its value).
                        var parent = Awaited(invocation).Parent;
                        if (parent is ExpressionStatementSyntax)
                        {
                            var lineSpan = invocation.GetLocation().GetLineSpan();
                            issues.Add(new ResultHandlingIssue
                            {
                                Severity = "Warning",
                                Message = $"Result of '{methodSymbol.Name}' is discarded: nothing checks IsSuccess, matches a case or returns it.",
                                Project = project.Name,
                                FilePath = documentPath,
                                Line = lineSpan.StartLinePosition.Line + 1,
                                Code = invocation.ToString(),
                                MethodName = methodSymbol.Name,
                            });
                        }
                        // Discarded if assigned to a discard ("_ = X()").
                        else if (parent is AssignmentExpressionSyntax assign
                                 && assign.Left is IdentifierNameSyntax id
                                 && string.Equals(id.Identifier.Text, "_", StringComparison.Ordinal))
                        {
                            var lineSpan = invocation.GetLocation().GetLineSpan();
                            issues.Add(new ResultHandlingIssue
                            {
                                Severity = "Warning",
                                Message = $"Result of '{methodSymbol.Name}' is explicitly discarded via '_'.",
                                Project = project.Name,
                                FilePath = documentPath,
                                Line = lineSpan.StartLinePosition.Line + 1,
                                Code = invocation.ToString(),
                                MethodName = methodSymbol.Name,
                            });
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ValidateResultHandlingTranslatorLog<RoslynCommandTranslatorBase>.ProjectScanFailed(Logger, project.Name, ex.GetType().Name, ex.Message);
                issues.Add(new ResultHandlingIssue
                {
                    Severity = "Error",
                    Message = $"Project scan failed: {ex.GetType().Name} — {ex.Message}",
                    Project = project.Name,
                    FilePath = string.Empty,
                    Line = 0,
                    Code = string.Empty,
                    MethodName = string.Empty,
                });
                continue;
            }
#pragma warning restore FDW014
#pragma warning restore CA1031
        }

        var data = new ResultHandlingValidationData
        {
            IssueCount = issues.Count,
            ProjectFilter = command.ProjectFilter ?? RoslynReportPlaceholders.All,
            Issues = issues,
        };

        var summary = $"Found {issues.Count} discarded result(s)";
        var result = new QueryResult<ResultHandlingValidationData>(summary, data);

        ValidateResultHandlingTranslatorLog<RoslynCommandTranslatorBase>.Found(Logger, issues.Count);

        return Result<QueryResult<ResultHandlingValidationData>>.Succeeded(result);
    }

    // The call with what only waits for it: `X()`, `X().ConfigureAwait(false)`, `await X()` and `await X().ConfigureAwait(false)` discard the same result.
    private static ExpressionSyntax Awaited(InvocationExpressionSyntax invocation)
    {
        ExpressionSyntax call = invocation;
        if (call.Parent is MemberAccessExpressionSyntax { Name.Identifier.Text: "ConfigureAwait", Parent: InvocationExpressionSyntax configured })
        {
            call = configured;
        }

        return call.Parent is AwaitExpressionSyntax awaited ? awaited : call;
    }
}
