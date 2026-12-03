using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>A quality rule, counted from its domain table by the summary.</summary>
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
    public override Task<IGenericResult<int?>> Count(MapCountProviders providers, ILogger logger, CancellationToken cancellationToken = default)
        => MapSummaryReader.Total(providers.QualityRules, cancellationToken);
}
