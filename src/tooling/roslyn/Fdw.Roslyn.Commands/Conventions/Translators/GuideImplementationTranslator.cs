using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Roslyn.Commands.Abstractions;
using Fdw.Roslyn.Commands.Abstractions.Results;
using Fdw.Roslyn.Commands.Conventions.Commands;
using Fdw.Roslyn.Commands.Conventions.Guides;
using Fdw.Roslyn.Commands.Conventions.Results;
using Fdw.Roslyn.Commands.Logging;
using Microsoft.CodeAnalysis;

namespace Fdw.Roslyn.Commands.Conventions.Translators;

/// <summary>
/// Translator for resolving the implementation guides that apply to a type or a project.
/// </summary>
[TypeOption(typeof(RoslynCommandTranslators), "GuideImplementation")]
public sealed class GuideImplementationTranslator
    : RoslynCommandTranslatorBase<GuideImplementationCommand, QueryResult<ImplementationGuideData>>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GuideImplementationTranslator"/> class.
    /// </summary>
    public GuideImplementationTranslator()
        : base("GuideImplementationTranslator", "Translates implementation guide commands")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(31015, 90003, 91004, 91010)]
    [ReturnsResultCodeRange(21024, 21025)]
    [ReturnsResultCodeRange(31035, 31037)]
    public override async Task<Result<QueryResult<ImplementationGuideData>>> Translate(
        GuideImplementationCommand command,
        Solution solution,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(command.GuidesPath))
        {
            return Failure.From(RoslynResultCodes.ByName("GuidesPathRequired"), Logger);
        }

        if (string.IsNullOrEmpty(command.TypeName) && string.IsNullOrEmpty(command.ProjectName))
        {
            return Failure.From(RoslynResultCodes.ByName("EitherTypeNameOrProjectNameRequired"), Logger);
        }

        GuideImplementationTranslatorLog<RoslynCommandTranslatorBase>.Resolving(Logger, command.GuidesPath);

        var catalog = await ImplementationGuideLoader.Load(command.GuidesPath, Logger, cancellationToken).ConfigureAwait(false);
        if (!catalog.HasSucceeded(out var catalogValue) || catalogValue is null)
            return catalog.PassUp<QueryResult<ImplementationGuideData>>();

        var target = await GuideTargetResolver
            .Resolve(solution, command.TypeName, command.ProjectName, Logger, cancellationToken)
            .ConfigureAwait(false);
        if (!target.HasSucceeded(out var targetValue) || targetValue is null)
            return target.PassUp<QueryResult<ImplementationGuideData>>();

        var guides = new List<ImplementationGuideInfo>();
        foreach (var page in catalogValue.Pages)
        {
            var abstractions = targetValue.Matches(page.Guide!);
            if (abstractions.Count == 0) continue;

            guides.Add(await ImplementationGuideAssembler
                .Assemble(page, catalogValue.Provenance, targetValue, abstractions, solution, cancellationToken)
                .ConfigureAwait(false));
        }

        if (guides.Count == 0)
        {
            return Failure.From(
                RoslynResultCodes.ByName("NoImplementationGuide"),
                Logger,
                ResultDetails.Create().With("Target", targetValue.Label));
        }

        GuideImplementationTranslatorLog<RoslynCommandTranslatorBase>.Resolved(Logger, guides.Count, targetValue.Label);

        var data = new ImplementationGuideData
        {
            Target = targetValue.Label,
            Count = guides.Count,
            Guides = guides
        };

        return Result<QueryResult<ImplementationGuideData>>.Succeeded(
            new QueryResult<ImplementationGuideData>(
                $"Found {guides.Count} implementation guide(s) for {targetValue.Label}",
                data));
    }
}
