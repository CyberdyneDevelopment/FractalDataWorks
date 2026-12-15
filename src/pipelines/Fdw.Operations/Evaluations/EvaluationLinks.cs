using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Results;
using Fdw.Operations.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// Attaches evaluations to subjects (FDW-3948): one row in the link table of the subject's kind, holding the subject's Id and the evaluation's Id. An evaluation attaches to a subject
/// once, and a detach retires the row. Nothing is assumed: an evaluation that does not exist, or judges another kind of subject, is refused.
/// </summary>
public sealed class EvaluationLinks : IEvaluationLinks
{
    private readonly IConfigurationGatewayProvider _gateways;
    private readonly IEvaluationConfigurationProvider _evaluations;
    private readonly ICitedConfigurations _cited;
    private readonly string _dataStoreName;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="EvaluationLinks"/> class.</summary>
    /// <param name="gateways">Supplies the gateway onto the configuration store, for the link tables.</param>
    /// <param name="evaluations">Reads an evaluation by name or Id.</param>
    /// <param name="cited">Says whether the subject an evaluation is put on exists, by the domain its kind of subject cites.</param>
    /// <param name="dataStoreName">The configuration data store.</param>
    /// <param name="logger">The logger.</param>
    public EvaluationLinks(IConfigurationGatewayProvider gateways, IEvaluationConfigurationProvider evaluations, ICitedConfigurations cited, string dataStoreName, ILogger<EvaluationLinks>? logger = null)
    {
        _gateways = gateways;
        _evaluations = evaluations;
        _cited = cited;
        _dataStoreName = dataStoreName;
        _logger = logger ?? NullLogger<EvaluationLinks>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Attach(string subjectKind, Guid subjectId, string evaluationName, CancellationToken cancellationToken = default)
    {
        var target = await Resolve(subjectKind, evaluationName, cancellationToken).ConfigureAwait(false);
        if (target.IsFailure || target.Value is not { } found)
        {
            return target;
        }

        // What the type's own configuration needs of the subjects judged at the kind, past where it attaches (FDW-9501): an HCL-LCL needs its fact reported there.
        var attachable = EvaluationTypes.ByName(found.Evaluation.Implementation).CheckAttach(found.Evaluation, found.Kind, _logger);
        if (attachable.IsFailure)
        {
            return attachable;
        }

        // The subject's key is a citation, not a foreign key, for a domain whose row's Id is unique among current rows only (FDW-6221).
        var cited = await _cited.StateOf(found.Kind.Cites, subjectId, cancellationToken).ConfigureAwait(false);
        if (cited.IsFailure)
        {
            return cited;
        }

        if (cited.Value == CitedStates.Absent)
        {
            return EvaluationRuleFailures.SubjectNotFound(evaluationName, subjectKind, subjectId, _logger);
        }

        if (cited.Value == CitedStates.Retired)
        {
            return EvaluationRuleFailures.SubjectRetired(evaluationName, subjectKind, subjectId, _logger);
        }

        var current = await Links(found.Kind, found.Gateway, subjectId, cancellationToken).ConfigureAwait(false);
        if (current.IsFailure || current.Value is null)
        {
            return current;
        }

        if (current.Value.Any(link => link.EvaluationId == found.Evaluation.Id))
        {
            return EvaluationRuleFailures.LinkExists(evaluationName, subjectKind, subjectId, _logger);
        }

        var link = new EvaluationLinkConfiguration { Id = Guid.CreateVersion7(), SubjectId = subjectId, EvaluationId = found.Evaluation.Id, CreateDate = DateTimeOffset.UtcNow };
        var inserted = await found.Gateway.Execute<ConfigurationWriteResult>(
            new ConfigurationSaveCommand<EvaluationLinkConfiguration>(link, replacesCurrent: false), Target(found.Kind), cancellationToken).ConfigureAwait(false);
        if (inserted.IsSuccess)
        {
            EvaluationLog.EvaluationAttached(_logger, evaluationName, subjectKind, subjectId);
        }

        return inserted;
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Detach(string subjectKind, Guid subjectId, string evaluationName, CancellationToken cancellationToken = default)
    {
        var target = await Resolve(subjectKind, evaluationName, cancellationToken).ConfigureAwait(false);
        if (target.IsFailure || target.Value is not { } found)
        {
            return target;
        }

        var current = await Links(found.Kind, found.Gateway, subjectId, cancellationToken).ConfigureAwait(false);
        if (current.IsFailure || current.Value is null)
        {
            return current;
        }

        var held = current.Value.FirstOrDefault(link => link.EvaluationId == found.Evaluation.Id);
        if (held is null)
        {
            return EvaluationRuleFailures.LinkAbsent(evaluationName, subjectKind, subjectId, _logger);
        }

        var retired = await found.Gateway.Execute<ConfigurationWriteResult>(
            new ConfigurationRetireCommand((KeyTypeBase)KeyTypes.ByName("Logical"), [held.Id], markDeleted: true), Target(found.Kind), cancellationToken).ConfigureAwait(false);
        if (retired.IsSuccess)
        {
            EvaluationLog.EvaluationDetached(_logger, evaluationName, subjectKind, subjectId);
        }

        return retired;
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<IEvaluationImplementationConfiguration>>> EvaluationsOf(string subjectKind, Guid subjectId, CancellationToken cancellationToken = default)
    {
        var kind = EvaluationSubjectKinds.ByName(subjectKind);
        if (ReferenceEquals(kind, EvaluationSubjectKinds.NotFound))
        {
            return EvaluationRuleFailures.KindUnknown(subjectKind, _logger).ToNewResult<IReadOnlyList<IEvaluationImplementationConfiguration>>();
        }

        var gateway = _gateways.Get(_dataStoreName);
        if (gateway.IsFailure || gateway.Value is not { } connection)
        {
            return gateway.ToNewResult<IReadOnlyList<IEvaluationImplementationConfiguration>>();
        }

        var links = await Links(kind, connection, subjectId, cancellationToken).ConfigureAwait(false);
        if (links.IsFailure || links.Value is null)
        {
            return links.ToNewResult<IReadOnlyList<IEvaluationImplementationConfiguration>>();
        }

        var found = new List<IEvaluationImplementationConfiguration>();
        foreach (var link in links.Value)
        {
            var stored = await _evaluations.Get(link.EvaluationId, cancellationToken).ConfigureAwait(false);
            if (stored.IsFailure || stored.Value is null)
            {
                return stored.IsFailure ? stored.ToNewResult<IReadOnlyList<IEvaluationImplementationConfiguration>>() : EvaluationRuleFailures.NotFound(link.EvaluationId.ToString("D"), _logger).ToNewResult<IReadOnlyList<IEvaluationImplementationConfiguration>>();
            }

            found.Add(stored.Value);
        }

        return GenericResult<IReadOnlyList<IEvaluationImplementationConfiguration>>.Success(found);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IReadOnlyList<Guid>>> SubjectsOf(string subjectKind, Guid evaluationId, CancellationToken cancellationToken = default)
    {
        var links = await LinksOf(subjectKind, evaluationId, cancellationToken).ConfigureAwait(false);
        return links.IsSuccess
            ? GenericResult<IReadOnlyList<Guid>>.Success([.. (links.Value ?? []).Select(link => link.SubjectId)])
            : links.ToNewResult<IReadOnlyList<Guid>>();
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IReadOnlyList<EvaluationSubjectLink>>> LinksOf(string subjectKind, Guid evaluationId, CancellationToken cancellationToken = default)
    {
        var kind = EvaluationSubjectKinds.ByName(subjectKind);
        if (ReferenceEquals(kind, EvaluationSubjectKinds.NotFound))
        {
            return EvaluationRuleFailures.KindUnknown(subjectKind, _logger).ToNewResult<IReadOnlyList<EvaluationSubjectLink>>();
        }

        var gateway = _gateways.Get(_dataStoreName);
        if (gateway.IsFailure || gateway.Value is not { } connection)
        {
            return gateway.ToNewResult<IReadOnlyList<EvaluationSubjectLink>>();
        }

        var command = new QueryCommandBuilder<EvaluationLinkConfiguration>(_dataStoreName, kind.PathName, kind.ContainerName)
            .Where("EvaluationId", evaluationId)
            .Where("IsCurrent", true)
            .Where("IsDeleted", false)
            .Build().Command;
        var rows = await connection.Execute<IEnumerable<EvaluationLinkConfiguration>>(command, Target(kind), cancellationToken).ConfigureAwait(false);
        return rows.IsSuccess
            ? GenericResult<IReadOnlyList<EvaluationSubjectLink>>.Success([.. (rows.Value ?? []).Select(link => new EvaluationSubjectLink(link.SubjectId, link.TenantId))])
            : rows.ToNewResult<IReadOnlyList<EvaluationSubjectLink>>();
    }

    private static DataStoreTarget Target(IEvaluationSubjectKind kind, string dataStoreName) => new(dataStoreName, kind.PathName, kind.ContainerName);

    private DataStoreTarget Target(IEvaluationSubjectKind kind) => Target(kind, _dataStoreName);

    private async Task<IGenericResult<EvaluationLinkTarget>> Resolve(
        string subjectKind, string evaluationName, CancellationToken cancellationToken)
    {
        var kind = EvaluationSubjectKinds.ByName(subjectKind);
        if (ReferenceEquals(kind, EvaluationSubjectKinds.NotFound))
        {
            return EvaluationRuleFailures.KindUnknown(subjectKind, _logger).ToNewResult<EvaluationLinkTarget>();
        }

        var stored = await _evaluations.Get(evaluationName, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (stored.IsFailure || stored.Value is not { } evaluation)
        {
            return stored.IsFailure
                ? stored.ToNewResult<EvaluationLinkTarget>()
                : EvaluationRuleFailures.NotFound(evaluationName, _logger).ToNewResult<EvaluationLinkTarget>();
        }

        // A type says where it attaches through the subjects it judges (FDW-9546).
        var type = EvaluationTypes.ByName(evaluation.Implementation);
        if (ReferenceEquals(type, EvaluationTypes.NotFound))
        {
            return EvaluationRuleFailures.TypeUnknown(evaluationName, evaluation.Implementation, _logger).ToNewResult<EvaluationLinkTarget>();
        }

        if (!type.CanAttachAt(kind))
        {
            return GenericResult.Failure(
                OperationsResultCodes.ByName("EvaluationSubjectNotJudged"),
                _logger,
                ResultDetails.Create().With("Evaluation", evaluationName).With("EvaluationType", type.Name).With("SubjectKind", kind.Name)
                    .With("Judges", string.Join(", ", type.Judges.Select(subject => subject.Name)))
                    .With("AttachesAt", string.Join(", ", EvaluationSubjectKinds.All().Where(type.CanAttachAt).Select(attachable => attachable.Name))))
                .ToNewResult<EvaluationLinkTarget>();
        }

        var gateway = _gateways.Get(_dataStoreName);
        return gateway.IsFailure || gateway.Value is not { } connection
            ? gateway.ToNewResult<EvaluationLinkTarget>()
            : GenericResult<EvaluationLinkTarget>.Success(new EvaluationLinkTarget(kind, connection, evaluation));
    }

    private async Task<IGenericResult<IReadOnlyList<EvaluationLinkConfiguration>>> Links(IEvaluationSubjectKind kind, IConfigurationGateway gateway, Guid subjectId, CancellationToken cancellationToken)
    {
        var command = new QueryCommandBuilder<EvaluationLinkConfiguration>(_dataStoreName, kind.PathName, kind.ContainerName)
            .Where("SubjectId", subjectId)
            .Where("IsCurrent", true)
            .Where("IsDeleted", false)
            .Build().Command;
        var rows = await gateway.Execute<IEnumerable<EvaluationLinkConfiguration>>(command, Target(kind), cancellationToken).ConfigureAwait(false);
        return rows.IsSuccess
            ? GenericResult<IReadOnlyList<EvaluationLinkConfiguration>>.Success([.. rows.Value ?? []])
            : rows.ToNewResult<IReadOnlyList<EvaluationLinkConfiguration>>();
    }
}
