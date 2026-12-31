using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Quality.Evaluations;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>A quality rule, an evaluation of a Quality type (FDW-9497), counted from the evaluation domain table by the summary.</summary>
[TypeOption(typeof(MapKindOptions), "QualityRule")]
[ExcludeFromCodeCoverage]
public sealed class QualityRuleMapKind : MapKindOptionBase
{
    /// <summary>Initializes a new instance of the <see cref="QualityRuleMapKind"/> class.</summary>
    public QualityRuleMapKind()
        : base("QualityRule")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result<int?>> Count(MapCountProviders providers, ILogger logger, CancellationToken cancellationToken = default)
        => MapSummaryReader.Total(
            providers.Evaluations,
            new FilterExpression
            {
                Root = new FilterCondition
                {
                    PropertyName = nameof(DomainConfiguration.Implementation),
                    Operator = FilterOperators.ByName("In"),
                    Value = EvaluationTypes.All().Values.OfType<IQualityEvaluationType>().Select(type => (object?)type.Name).ToList(),
                },
            },
            cancellationToken);
}
