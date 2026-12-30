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
    private readonly IReadOnlyList<IEvaluationSubjectChangeRight> _rights;
    private readonly ILogger<EvaluationLinks> _logger;

    /// <summary>Initializes a new instance of the <see cref="EvaluationLinks"/> class.</summary>
    /// <param name="gateways">Supplies the gateway onto the configuration store, for the link tables.</param>
    /// <param name="evaluations">Reads an evaluation by name or Id.</param>
    /// <param name="cited">Says whether the subject an evaluation is put on exists, by the domain its kind of subject cites.</param>
    /// <param name="dataStoreName">The configuration data store.</param>
    /// <param name="rights">Judge who may change a subject's evaluations.</param>
    /// <param name="logger">The logger.</param>
    public EvaluationLinks(IConfigurationGatewayProvider gateways, IEvaluationConfigurationProvider evaluations, ICitedConfigurations cited, string dataStoreName,
        IEnumerable<IEvaluationSubjectChangeRight> rights, ILogger<EvaluationLinks>? logger = null)
    {
        _gateways = gateways;
        _evaluations = evaluations;
        _cited = cited;
        _dataStoreName = dataStoreName;
        _rights = [.. rights];
        _logger = logger ?? NullLogger<EvaluationLinks>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Attach(string subjectKind, Guid subjectId, string evaluationName, CancellationToken cancellationToken = default)
    {
        var target = await Resolve(subjectKind, evaluationName, cancellationToken).ConfigureAwait(false);
        if (!target.HasSucceeded(out var targetValue) || targetValue is not { } found)
        {
            return target.PassUp();
        }

        // What the type's own configuration needs of the subjects judged at the kind, past where it attaches (FDW-9501): an HCL-LCL needs its fact reported there.
        var attachable = EvaluationTypes.ByName(found.Evaluation.Implementation).CheckAttach(found.Evaluation, found.Kind, _logger);
        if (!attachable.IsSuccess)
        {
            return attachable;
        }

        // The subject's key is a citation, not a foreign key, for a domain whose row's Id is unique among current rows only (FDW-6221).
        var cited = await _cited.StateOf(found.Kind.Cites, subjectId, cancellationToken).ConfigureAwait(false);
        if (!cited.HasSucceeded(out var citedValue))
        {
            return cited.PassUp();
        }

        if (citedValue == CitedStates.Absent)
        {
            return EvaluationRuleFailures.SubjectNotFound(evaluationName, subjectKind, subjectId, _logger);
        }

        if (citedValue == CitedStates.Retired)
        {
            return EvaluationRuleFailures.SubjectRetired(evaluationName, subjectKind, subjectId, _logger);
        }

        var permitted = await MayChange(found.Kind, subjectId, cancellationToken).ConfigureAwait(false);
        if (!permitted.IsSuccess)
        {
            return permitted;
        }

        var current = await Links(found.Kind, found.Gateway, subjectId, cancellationToken).ConfigureAwait(false);
        if (!current.HasSucceeded(out var currentValue) || currentValue is null)
        {
            return current.PassUp();
        }

        if (currentValue.Any(link => link.EvaluationId == found.Evaluation.Id))
        {
            return EvaluationRuleFailures.LinkExists(evaluationName, subjectKind, subjectId, _logger);
        }

        var link = new EvaluationLinkConfiguration { Id = Guid.CreateVersion7(), SubjectId = subjectId, EvaluationId = found.Evaluation.Id, CreateDate = DateTimeOffset.UtcNow };
        var inserted = await found.Gateway.Execute<ConfigurationWriteResult>(
            new ConfigurationSaveCommand<EvaluationLinkConfiguration>(link, replacesCurrent: false), Target(found.Kind), cancellationToken).ConfigureAwait(false);
        if (inserted.HasSucceeded(out _))
        {
            EvaluationLog<EvaluationLinks>.EvaluationAttached(_logger, evaluationName, subjectKind, subjectId);
        }

        return inserted.WithoutValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Detach(string subjectKind, Guid subjectId, string evaluationName, CancellationToken cancellationToken = default)
    {
        var target = await Resolve(subjectKind, evaluationName, cancellationToken).ConfigureAwait(false);
        if (!target.HasSucceeded(out var targetValue) || targetValue is not { } found)
        {
            return target.PassUp();
        }

        var permitted = await MayChange(found.Kind, subjectId, cancellationToken).ConfigureAwait(false);
        if (!permitted.IsSuccess)
        {
            return permitted;
        }

        var current = await Links(found.Kind, found.Gateway, subjectId, cancellationToken).ConfigureAwait(false);
        if (!current.HasSucceeded(out var currentValue) || currentValue is null)
        {
            return current.PassUp();
        }

        var held = currentValue.FirstOrDefault(link => link.EvaluationId == found.Evaluation.Id);
        if (held is null)
        {
            return EvaluationRuleFailures.LinkAbsent(evaluationName, subjectKind, subjectId, _logger);
        }

        var retired = await found.Gateway.Execute<ConfigurationWriteResult>(
            new ConfigurationRetireCommand((KeyTypeBase)KeyTypes.ByName("Logical"), [held.Id], markDeleted: true), Target(found.Kind), cancellationToken).ConfigureAwait(false);
        if (retired.HasSucceeded(out _))
        {
            EvaluationLog<EvaluationLinks>.EvaluationDetached(_logger, evaluationName, subjectKind, subjectId);
        }

        return retired.WithoutValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<IEvaluationImplementationConfiguration>>> EvaluationsOf(string subjectKind, Guid subjectId, CancellationToken cancellationToken = default)
    {
        var kind = EvaluationSubjectKinds.ByName(subjectKind);
        if (ReferenceEquals(kind, EvaluationSubjectKinds.NotFound))
        {
            return EvaluationRuleFailures.KindUnknown(subjectKind, _logger).PassUp<IReadOnlyList<IEvaluationImplementationConfiguration>>();
        }

        var gateway = _gateways.Get(_dataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is not { } connection)
        {
            return gateway.PassUp<IReadOnlyList<IEvaluationImplementationConfiguration>>();
        }

        var links = await Links(kind, connection, subjectId, cancellationToken).ConfigureAwait(false);
        if (!links.HasSucceeded(out var linksValue) || linksValue is null)
        {
            return links.PassUp<IReadOnlyList<IEvaluationImplementationConfiguration>>();
        }

        var found = new List<IEvaluationImplementationConfiguration>();
        foreach (var link in linksValue)
        {
            var stored = await _evaluations.Get(link.EvaluationId, cancellationToken).ConfigureAwait(false);
            if (!stored.HasSucceeded(out var storedValue) || storedValue is null)
            {
                return !stored.IsNone ? stored.PassUp<IReadOnlyList<IEvaluationImplementationConfiguration>>() : EvaluationRuleFailures.NotFound(link.EvaluationId.ToString("D"), _logger).PassUp<IReadOnlyList<IEvaluationImplementationConfiguration>>();
            }

            found.Add(storedValue);
        }

        return Result<IReadOnlyList<IEvaluationImplementationConfiguration>>.Succeeded(found);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<Guid>>> SubjectsOf(string subjectKind, Guid evaluationId, CancellationToken cancellationToken = default)
    {
        var links = await LinksOf(subjectKind, evaluationId, cancellationToken).ConfigureAwait(false);
        return links.HasSucceeded(out var linksValue) && linksValue is not null
            ? Result<IReadOnlyList<Guid>>.Succeeded([.. linksValue.Select(link => link.SubjectId)])
            : links.PassUp<IReadOnlyList<Guid>>();
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<EvaluationSubjectLink>>> LinksOf(string subjectKind, Guid evaluationId, CancellationToken cancellationToken = default)
    {
        var kind = EvaluationSubjectKinds.ByName(subjectKind);
        if (ReferenceEquals(kind, EvaluationSubjectKinds.NotFound))
        {
            return EvaluationRuleFailures.KindUnknown(subjectKind, _logger).PassUp<IReadOnlyList<EvaluationSubjectLink>>();
        }

        var gateway = _gateways.Get(_dataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is not { } connection)
        {
            return gateway.PassUp<IReadOnlyList<EvaluationSubjectLink>>();
        }

        var command = new QueryCommandBuilder<EvaluationLinkConfiguration>(_dataStoreName, kind.PathName, kind.ContainerName)
            .Where("EvaluationId", evaluationId)
            .Where("IsCurrent", true)
            .Where("IsDeleted", false)
            .Build().Command;
        var rows = await connection.Execute<IEnumerable<EvaluationLinkConfiguration>>(command, Target(kind), cancellationToken).ConfigureAwait(false);
        return rows.HasSucceeded(out var rowsValue) && rowsValue is not null
            ? Result<IReadOnlyList<EvaluationSubjectLink>>.Succeeded([.. rowsValue.Select(link => new EvaluationSubjectLink(link.SubjectId, link.TenantId))])
            : rows.PassUp<IReadOnlyList<EvaluationSubjectLink>>();
    }

    // A kind that takes a right and has no judge registered is refused, never let through.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> MayChange(IEvaluationSubjectKind kind, Guid subjectId, CancellationToken cancellationToken)
    {
        if (!kind.ChangeTakesARight)
        {
            return Result.Succeeded();
        }

        return _rights.FirstOrDefault(right => right.Judges(kind)) is { } judge
            ? await judge.MayChange(kind, subjectId, cancellationToken).ConfigureAwait(false)
            : Failure.From(EvaluationSubjectRightLog<EvaluationLinks>.RightUnavailable(_logger, kind.Name, subjectId));
    }

    private static DataStoreTarget Target(IEvaluationSubjectKind kind, string dataStoreName) => new(dataStoreName, kind.PathName, kind.ContainerName);

    private DataStoreTarget Target(IEvaluationSubjectKind kind) => Target(kind, _dataStoreName);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<EvaluationLinkTarget>> Resolve(
        string subjectKind, string evaluationName, CancellationToken cancellationToken)
    {
        var kind = EvaluationSubjectKinds.ByName(subjectKind);
        if (ReferenceEquals(kind, EvaluationSubjectKinds.NotFound))
        {
            return EvaluationRuleFailures.KindUnknown(subjectKind, _logger).PassUp<EvaluationLinkTarget>();
        }

        var stored = await _evaluations.Get(evaluationName, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!stored.HasSucceeded(out var storedValue) || storedValue is not { } evaluation)
        {
            return !stored.IsNone
                ? stored.PassUp<EvaluationLinkTarget>()
                : EvaluationRuleFailures.NotFound(evaluationName, _logger).PassUp<EvaluationLinkTarget>();
        }

        // A type says where it attaches through the subjects it judges (FDW-9546).
        var type = EvaluationTypes.ByName(evaluation.Implementation);
        if (ReferenceEquals(type, EvaluationTypes.NotFound))
        {
            return EvaluationRuleFailures.TypeUnknown(evaluationName, evaluation.Implementation, _logger).PassUp<EvaluationLinkTarget>();
        }

        if (!type.CanAttachAt(kind))
        {
            return Failure.From(
                OperationsResultCodes.ByName("EvaluationSubjectNotJudged"),
                _logger,
                ResultDetails.Create().With("Evaluation", evaluationName).With("EvaluationType", type.Name).With("SubjectKind", kind.Name)
                    .With("Judges", string.Join(", ", type.Judges.Select(subject => subject.Name)))
                    .With("AttachesAt", string.Join(", ", EvaluationSubjectKinds.All().Where(type.CanAttachAt).Select(attachable => attachable.Name))));
        }

        var gateway = _gateways.Get(_dataStoreName);
        return !gateway.HasSucceeded(out var gatewayValue) || gatewayValue is not { } connection
            ? gateway.PassUp<EvaluationLinkTarget>()
            : Result<EvaluationLinkTarget>.Succeeded(new EvaluationLinkTarget(kind, connection, evaluation));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<EvaluationLinkConfiguration>>> Links(IEvaluationSubjectKind kind, IConfigurationGateway gateway, Guid subjectId, CancellationToken cancellationToken)
    {
        var command = new QueryCommandBuilder<EvaluationLinkConfiguration>(_dataStoreName, kind.PathName, kind.ContainerName)
            .Where("SubjectId", subjectId)
            .Where("IsCurrent", true)
            .Where("IsDeleted", false)
            .Build().Command;
        var rows = await gateway.Execute<IEnumerable<EvaluationLinkConfiguration>>(command, Target(kind), cancellationToken).ConfigureAwait(false);
        return rows.HasSucceeded(out var rowsValue) && rowsValue is not null
            ? Result<IReadOnlyList<EvaluationLinkConfiguration>>.Succeeded([.. rowsValue])
            : rows.PassUp<IReadOnlyList<EvaluationLinkConfiguration>>();
    }
}
