using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Evaluations.ExecutionMonitor;

/// <summary>
/// Reads the subjects the enabled ExecutionMonitor evaluations watch (FDW-9502): each evaluation's links of the kind asked for, each subject once under its link's tenant. A link
/// with no tenant is logged and left out, never given one.
/// </summary>
public sealed class ExecutionMonitorSubjects : IExecutionMonitorSubjects
{
    private readonly IEvaluationConfigurationProvider _evaluations;
    private readonly IEvaluationLinks _links;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="ExecutionMonitorSubjects"/> class.</summary>
    /// <param name="evaluations">Reads the ExecutionMonitor evaluations.</param>
    /// <param name="links">Reads the subjects each evaluation is attached to.</param>
    /// <param name="logger">The logger.</param>
    public ExecutionMonitorSubjects(IEvaluationConfigurationProvider evaluations, IEvaluationLinks links, ILogger<ExecutionMonitorSubjects>? logger = null)
    {
        _evaluations = evaluations;
        _links = links;
        _logger = logger ?? NullLogger<ExecutionMonitorSubjects>.Instance;
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IReadOnlyList<WatchedSubject>>> Of(IEvaluationSubjectKind kind, CancellationToken cancellationToken = default)
    {
        var monitors = await _evaluations.Find<ExecutionMonitorEvaluationConfiguration>(evaluation => evaluation.IsEnabled, cancellationToken).ConfigureAwait(false);
        if (monitors.IsFailure)
        {
            return monitors.ToNewResult<IReadOnlyList<WatchedSubject>>();
        }

        var watched = new HashSet<WatchedSubject>();
        foreach (var monitor in monitors.Value ?? [])
        {
            var links = await _links.LinksOf(kind.Name, monitor.Id, cancellationToken).ConfigureAwait(false);
            if (links.IsFailure)
            {
                return links.ToNewResult<IReadOnlyList<WatchedSubject>>();
            }

            foreach (var link in links.Value ?? [])
            {
                if (link.TenantId is not { } tenantId)
                {
                    EvaluationLog.ExecutionMonitorLinkHasNoTenant(_logger, monitor.Id, kind.Name, link.SubjectId);
                    continue;
                }

                watched.Add(new WatchedSubject(link.SubjectId, tenantId));
            }
        }

        EvaluationLog.ExecutionMonitorSubjectsRead(_logger, (monitors.Value ?? []).Count, watched.Count, kind.Name);
        return GenericResult<IReadOnlyList<WatchedSubject>>.Success([.. watched.OrderBy(subject => subject.SubjectId)]);
    }
}
