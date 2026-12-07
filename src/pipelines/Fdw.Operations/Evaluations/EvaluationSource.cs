using Fdw.Services.Abstractions;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Configuration;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// Finds the evaluations attached to a subject (FDW-3936): reads the current links in the link table of the subject's kind, then each evaluation through its configuration
/// provider, in the scope of the caller's tenant, and refuses one that cannot be judged.
/// </summary>
public sealed class EvaluationSource : IEvaluationSource
{
    private readonly IConfigurationGatewayProvider _gateways;
    private readonly IEvaluationConfigurationProvider _evaluations;
    private readonly string _dataStoreName;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="EvaluationSource"/> class.</summary>
    /// <param name="gateways">Supplies the gateway onto the configuration store, for the link tables.</param>
    /// <param name="evaluations">Reads an evaluation by Id.</param>
    /// <param name="dataStoreName">The configuration data store.</param>
    /// <param name="logger">The logger.</param>
    public EvaluationSource(IConfigurationGatewayProvider gateways, IEvaluationConfigurationProvider evaluations, string dataStoreName, ILogger<EvaluationSource>? logger = null)
    {
        _gateways = gateways;
        _evaluations = evaluations;
        _dataStoreName = dataStoreName;
        _logger = logger ?? NullLogger<EvaluationSource>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<IEvaluationDefinition>>> For(EvaluationSubject subject, CancellationToken cancellationToken = default)
    {
        var kind = EvaluationSubjectKinds.ByName(subject.Kind);
        if (ReferenceEquals(kind, EvaluationSubjectKinds.NotFound))
        {
            return EvaluationRuleFailures.KindUnknown(subject.Kind, _logger).ToNewResult<IReadOnlyList<IEvaluationDefinition>>();
        }

        var links = await Links(kind, subject, cancellationToken).ConfigureAwait(false);
        if (links.IsFailure || links.Value is null)
        {
            return links.ToNewResult<IReadOnlyList<IEvaluationDefinition>>();
        }

        var definitions = new List<IEvaluationDefinition>();
        foreach (var link in links.Value)
        {
            var definition = await Definition(link, subject, cancellationToken).ConfigureAwait(false);
            if (definition.IsFailure || definition.Value is null)
            {
                return definition.ToNewResult<IReadOnlyList<IEvaluationDefinition>>();
            }

            definitions.Add(definition.Value);
        }

        EvaluationLog.EvaluationsLoaded(_logger, subject.Kind, subject.Name, definitions.Count);
        return GenericResult<IReadOnlyList<IEvaluationDefinition>>.Success(definitions);
    }

    private async Task<IGenericResult<IReadOnlyList<EvaluationLinkConfiguration>>> Links(IEvaluationSubjectKind kind, EvaluationSubject subject, CancellationToken cancellationToken)
    {
        var gateway = _gateways.Get(_dataStoreName);
        if (gateway.IsFailure || gateway.Value is not { } connection)
        {
            return gateway.ToNewResult<IReadOnlyList<EvaluationLinkConfiguration>>();
        }

        var command = new QueryCommandBuilder<EvaluationLinkConfiguration>(_dataStoreName, kind.PathName, kind.ContainerName)
            .Where("SubjectId", subject.SubjectId)
            .Where("IsCurrent", true)
            .Where("IsDeleted", false)
            .Build().Command;
        var rows = await connection.Execute<IEnumerable<EvaluationLinkConfiguration>>(command, new DataStoreTarget(_dataStoreName, kind.PathName, kind.ContainerName), cancellationToken).ConfigureAwait(false);
        return rows.IsSuccess
            ? GenericResult<IReadOnlyList<EvaluationLinkConfiguration>>.Success([.. rows.Value ?? []])
            : rows.ToNewResult<IReadOnlyList<EvaluationLinkConfiguration>>();
    }

    private async Task<IGenericResult<IEvaluationDefinition>> Definition(EvaluationLinkConfiguration link, EvaluationSubject subject, CancellationToken cancellationToken)
    {
        var stored = await _evaluations.Get(link.EvaluationId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (stored.IsFailure)
        {
            return stored.ToNewResult<IEvaluationDefinition>();
        }

        // Why a link to an evaluation that is not there is a failure: a read that finds nothing is success with no value, and a list built from it would carry no value either,
        // so the subject would be judged against evaluations that were never read. The link names an evaluation, and the evaluation is not there.
        if (stored.Value is null)
        {
            return EvaluationRuleFailures.NotFound(link.EvaluationId.ToString(), _logger).ToNewResult<IEvaluationDefinition>();
        }

        var definition = EvaluationDefinitions.From(stored.Value, _logger);
        if (definition.IsFailure || definition.Value is null)
        {
            return definition;
        }

        return string.Equals(definition.Value.Type.SubjectKind, subject.Kind, StringComparison.Ordinal)
            ? definition
            : EvaluationRuleFailures.KindMismatch(stored.Value.Name, definition.Value.Type.SubjectKind, subject.Kind, _logger).ToNewResult<IEvaluationDefinition>();
    }
}
