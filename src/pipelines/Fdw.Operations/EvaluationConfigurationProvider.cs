using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations;

/// <summary>The evaluations of a tenant, by name or Id (FDW-3936).</summary>
/// <remarks>
/// Evaluation's <c>Description</c> is not a column of its implementation table (FDW-7205, a group of FDW-6208): it is a row of the descriptions table under the
/// description type <c>Evaluation</c>, written in the unit of the save, read with every member this provider composes with its filled members, and removed with the member. The
/// text is kept under the Id of the domain row, which the provider stamps onto the implementation. A list search finds an evaluation by its name and its description (FDW-8146).
/// The children of an evaluation whose type <see cref="IDescribesItsChildren"/> (a QualityInReferenceSet evaluation's values, FDW-9497) are described as owned by it: written
/// in the unit of its save, filled on every read that composes it, removed with it, and searched with it.
/// </remarks>
public sealed class EvaluationConfigurationProvider
    : DomainConfigurationProviderBase<IEvaluationImplementationConfiguration>,
      IEvaluationConfigurationProvider,
      IConfigurationWriteObserver<IEvaluationImplementationConfiguration>,
      IConfigurationReadObserver<IEvaluationImplementationConfiguration>,
      IConfigurationOwnText<IEvaluationImplementationConfiguration>,
      IReferencedConfigurationProvider<IEvaluationImplementationConfiguration>,
      IConfigurationTableCarriesTenant,
      IConfigurationChangeAdmission<IEvaluationImplementationConfiguration>
{
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionReader _reader;
    private readonly IDescriptionQueries _queries;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<EvaluationConfigurationProvider> _logger;

    /// <summary>Initializes a new instance of the <see cref="EvaluationConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="writer">Writes each evaluation's description in the unit of its save (FDW-7205).</param>
    /// <param name="reader">Reads the texts of the described children of the evaluations read (FDW-9497).</param>
    /// <param name="queries">Lets a list search the descriptions of the evaluations and read each one's own with its row (FDW-8146).</param>
    /// <param name="scopes">Opens the scope the rights are judged in.</param>
    public EvaluationConfigurationProvider(
        ILogger<EvaluationConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName,
        IDescriptionWriter writer,
        IDescriptionReader reader,
        IDescriptionQueries queries,
        IServiceScopeFactory scopes)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        _writer = writer;
        _reader = reader;
        _queries = queries;
        _scopes = scopes;
        _logger = logger ?? NullLogger<EvaluationConfigurationProvider>.Instance;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(DomainConfiguration.Name)];

    /// <inheritdoc />
    public string DescriptionType => EvaluationDescriptionType.OptionName;

    /// <inheritdoc />
    /// <remarks>
    /// Every evaluation type's described children, read from the collection on each search: an evaluation type is an option a package adds, so no list fixed when the
    /// provider is built could hold them all.
    /// </remarks>
    public IReadOnlyList<string> ContainedDescriptionTypes =>
        [.. EvaluationTypes.All().Values.OfType<IDescribesItsChildren>().Select(type => type.ChildDescriptionType).Distinct(StringComparer.Ordinal)];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc />
    public void SetOwnText(IEvaluationImplementationConfiguration record, string text) => record.Description = text;

    /// <inheritdoc />
    /// <remarks>
    /// An evaluation saved with no text removes the one it had; nothing invents one. The texts of its described children are the ones the save carries for the
    /// children it holds after the save: a child saved with no text has none, and the texts of children it no longer holds go.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Written(IEvaluationImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var described = await _writer.Describe(DescriptionType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken).ConfigureAwait(false);
        return !described.IsSuccess || EvaluationTypes.ByName(record.Implementation) is not IDescribesItsChildren children
            ? described
            : await _writer.DescribeOwned(
                children.ChildDescriptionType, DescriptionSubType, new DescriptionOwner(record.Id, record.Name), children.ChildTexts(record), unit, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The texts of the described children are read once for each kind of child, and only for the evaluations that hold one: a read of evaluations that hold no
    /// described child reads no text (FDW-6124's rule).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Read(IReadOnlyList<IEvaluationImplementationConfiguration> records, DateTimeOffset? asOf, CancellationToken cancellationToken = default)
    {
        List<(IEvaluationImplementationConfiguration Record, IDescribesItsChildren Children)> holding = [];
        foreach (var record in records)
        {
            if (EvaluationTypes.ByName(record.Implementation) is IDescribesItsChildren children && children.ChildTexts(record).Count > 0)
            {
                holding.Add((record, children));
            }
        }

        foreach (var kind in holding.GroupBy(held => held.Children.ChildDescriptionType, StringComparer.Ordinal))
        {
            var texts = await _reader.ReadOwnedBy(kind.Key, DescriptionSubType, [.. kind.Select(held => held.Record.Id)], cancellationToken).ConfigureAwait(false);
            if (!texts.HasSucceeded(out var textsValue) || textsValue is not { } read)
            {
                return texts.PassUp();
            }

            IReadOnlyDictionary<Guid, string> byChild = read.ToDictionary(text => text.Key, text => text.Value.Text);
            foreach (var (record, children) in kind)
            {
                children.FillChildTexts(record, byChild);
            }
        }

        return Result.Succeeded();
    }

    /// <inheritdoc />
    /// <remarks>
    /// An evaluation's descriptions name it, so they go with it, in every language, before it is retired: its own, and those of its described children of every kind
    /// an evaluation type states.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var about = await _writer.DeleteAbout(DescriptionType, memberId, unit, cancellationToken).ConfigureAwait(false);
        foreach (var childType in ContainedDescriptionTypes)
        {
            if (!about.IsSuccess)
            {
                return about;
            }

            about = await _writer.DeleteOwnedBy(childType, memberId, unit, cancellationToken).ConfigureAwait(false);
        }

        return about;
    }

    /// <inheritdoc />
    /// <remarks>A new evaluation is attached to nothing.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> AdmitsNew(
        IEvaluationImplementationConfiguration record, bool placeStated, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => Task.FromResult(Result.Succeeded());

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> AdmitsChange(
        ConfigurationStoredMember stored, IEvaluationImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => MayChangeAttached(stored.Id, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> AdmitsDelete(ConfigurationStoredMember stored, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => MayChangeAttached(stored.Id, cancellationToken);

    // Turning an evaluation on or off, changing it or deleting it changes every pipeline and component it is attached to (FDW-11040).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> MayChangeAttached(Guid evaluationId, CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();
        if (scope.ServiceProvider.GetService<IEvaluationLinks>() is not { } links
            || scope.ServiceProvider.GetService<IAuthenticationContextAccessor>() is not { } authentication)
            return Failure.From(EvaluationSubjectRightLog<EvaluationConfigurationProvider>.AttachmentsNotReadable(_logger, evaluationId));

        var rights = scope.ServiceProvider.GetServices<IEvaluationSubjectChangeRight>().ToList();
        var attached = await Attached(links, rights, authentication, evaluationId, cancellationToken).ConfigureAwait(false);
        if (!attached.HasSucceeded(out var subjects) || subjects is null) return attached.PassUp();

        foreach (var (judge, kind, subjectId) in subjects)
        {
            var permitted = await judge.MayChange(kind, subjectId, cancellationToken).ConfigureAwait(false);
            if (!permitted.IsSuccess) return permitted;
        }

        return Result.Succeeded();
    }

    // What the evaluation is attached to and takes a right to change, each with what judges it. Read as the system, so an attachment of another tenant counts too.
    // A link to a subject that is no longer there changes nothing.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<(IEvaluationSubjectChangeRight Judge, IEvaluationSubjectKind Kind, Guid SubjectId)>>> Attached(
        IEvaluationLinks links, List<IEvaluationSubjectChangeRight> rights, IAuthenticationContextAccessor authentication, Guid evaluationId,
        CancellationToken cancellationToken)
    {
        using var system = new SystemAuthenticationContextScope(authentication);
        List<(IEvaluationSubjectChangeRight Judge, IEvaluationSubjectKind Kind, Guid SubjectId)> subjects = [];
        foreach (var kind in EvaluationSubjectKinds.All().Where(kind => kind.ChangeTakesARight))
        {
            var read = await links.LinksOf(kind.Name, evaluationId, cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var found) || found is null)
                return read.PassUp<IReadOnlyList<(IEvaluationSubjectChangeRight, IEvaluationSubjectKind, Guid)>>();

            foreach (var link in found)
            {
                if (rights.Find(right => right.Judges(kind)) is not { } judge)
                    return Failure.From(EvaluationSubjectRightLog<EvaluationConfigurationProvider>.RightUnavailable(_logger, kind.Name, link.SubjectId));

                var exists = await judge.Exists(kind, link.SubjectId, cancellationToken).ConfigureAwait(false);
                if (!exists.HasSucceeded(out var there))
                    return exists.PassUp<IReadOnlyList<(IEvaluationSubjectChangeRight, IEvaluationSubjectKind, Guid)>>();
                if (there)
                    subjects.Add((judge, kind, link.SubjectId));
            }
        }

        return Result<IReadOnlyList<(IEvaluationSubjectChangeRight, IEvaluationSubjectKind, Guid)>>.Succeeded(subjects);
    }
}
