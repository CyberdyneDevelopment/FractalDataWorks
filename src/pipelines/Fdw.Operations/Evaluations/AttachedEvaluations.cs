using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// Reads the evaluations attached to one subject (FDW-9499): the current links in the link table of the kind it is attached at, then each evaluation, whole, through the
/// domain's configuration provider. A link to an evaluation that is not there is a failure, never a shorter list.
/// </summary>
internal sealed class AttachedEvaluations
{
    private readonly IConfigurationGatewayProvider _gateways;
    private readonly IEvaluationConfigurationProvider _evaluations;
    private readonly string _dataStoreName;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="AttachedEvaluations"/> class.</summary>
    /// <param name="gateways">Supplies the gateway onto the configuration store, for the link tables.</param>
    /// <param name="evaluations">Reads an evaluation by Id.</param>
    /// <param name="dataStoreName">The configuration data store.</param>
    /// <param name="logger">The logger.</param>
    public AttachedEvaluations(IConfigurationGatewayProvider gateways, IEvaluationConfigurationProvider evaluations, string dataStoreName, ILogger<AttachedEvaluations>? logger = null)
    {
        _gateways = gateways;
        _evaluations = evaluations;
        _dataStoreName = dataStoreName;
        _logger = logger ?? NullLogger<AttachedEvaluations>.Instance;
    }

    /// <summary>Reads the evaluations attached to a subject.</summary>
    /// <param name="kind">The kind the subject is attached at.</param>
    /// <param name="subjectId">The Id of the subject.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The evaluations as stored, in the order of their links; a failure when a link or an evaluation cannot be read.</returns>
    public async Task<IGenericResult<IReadOnlyList<IEvaluationImplementationConfiguration>>> Read(IEvaluationSubjectKind kind, Guid subjectId, CancellationToken cancellationToken = default)
    {
        var links = await Links(kind, subjectId, cancellationToken).ConfigureAwait(false);
        if (links.IsFailure || links.Value is null)
        {
            return links.ToNewResult<IReadOnlyList<IEvaluationImplementationConfiguration>>();
        }

        var stored = new List<IEvaluationImplementationConfiguration>();
        foreach (var link in links.Value)
        {
            var read = await _evaluations.Get(link.EvaluationId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken)
                .ConfigureAwait(false);
            if (read.IsFailure)
            {
                return read.ToNewResult<IReadOnlyList<IEvaluationImplementationConfiguration>>();
            }

            if (read.Value is not { } evaluation)
            {
                return EvaluationRuleFailures.NotFound(link.EvaluationId.ToString(), _logger).ToNewResult<IReadOnlyList<IEvaluationImplementationConfiguration>>();
            }

            stored.Add(evaluation);
        }

        return GenericResult<IReadOnlyList<IEvaluationImplementationConfiguration>>.Success(stored);
    }

    private async Task<IGenericResult<IReadOnlyList<EvaluationLinkConfiguration>>> Links(IEvaluationSubjectKind kind, Guid subjectId, CancellationToken cancellationToken)
    {
        var gateway = _gateways.Get(_dataStoreName);
        if (gateway.IsFailure || gateway.Value is not { } connection)
        {
            return gateway.ToNewResult<IReadOnlyList<EvaluationLinkConfiguration>>();
        }

        var command = new QueryCommandBuilder<EvaluationLinkConfiguration>(_dataStoreName, kind.PathName, kind.ContainerName)
            .Where("SubjectId", subjectId)
            .Where("IsCurrent", true)
            .Where("IsDeleted", false)
            .Build().Command;
        var rows = await connection.Execute<IEnumerable<EvaluationLinkConfiguration>>(command, new DataStoreTarget(_dataStoreName, kind.PathName, kind.ContainerName), cancellationToken)
            .ConfigureAwait(false);
        return rows.IsSuccess
            ? GenericResult<IReadOnlyList<EvaluationLinkConfiguration>>.Success([.. rows.Value ?? []])
            : rows.ToNewResult<IReadOnlyList<EvaluationLinkConfiguration>>();
    }
}
