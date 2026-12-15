using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Configuration;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// Closes the evaluation links of removed subjects in the unit of the write that removes them (FDW-8120). The links are the evaluation domain's rows, so that
/// domain writes them, whichever domain removed the subject.
/// </summary>
public sealed class EvaluationSubjectRelease : IEvaluationSubjectRelease
{
    private readonly string _dataStoreName;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="EvaluationSubjectRelease"/> class.</summary>
    /// <param name="dataStoreName">The connection the evaluation links are read from and written to.</param>
    /// <param name="logger">The logger.</param>
    public EvaluationSubjectRelease(string dataStoreName, ILogger<EvaluationSubjectRelease>? logger = null)
    {
        _dataStoreName = dataStoreName;
        _logger = logger ?? NullLogger<EvaluationSubjectRelease>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Release(
        IEvaluationSubjectKind kind, IReadOnlyCollection<Guid> subjectIds, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var declared = unit.Container(kind.PathName, kind.ContainerName);
        if (declared.IsFailure)
        {
            return declared;
        }

        EvaluationLog.SubjectLinksReleasing(_logger, subjectIds.Count, kind.Name);
        var links = new DataStoreTarget(_dataStoreName, kind.PathName, kind.ContainerName);
        foreach (var subjectId in subjectIds)
        {
            var closed = await unit.Write(
                new ConfigurationRetireCommand(
                    new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(EvaluationLinkConfiguration.SubjectId)] = subjectId },
                    markDeleted: true),
                links,
                cancellationToken).ConfigureAwait(false);
            if (closed.IsFailure)
            {
                return closed;
            }
        }

        return GenericResult.Success();
    }
}
