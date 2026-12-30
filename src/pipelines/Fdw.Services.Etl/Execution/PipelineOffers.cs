using Fdw.Services.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Extensions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// The offers of pipelines (FDW-6135): the pipeline's own configuration in <c>pipe.PipelineOffer</c>, a child record written and retired through the configuration save and retire path and read through
/// the platform's configuration gateway, in the caller's tenant (the row-level security of the tenant filters what is read). It reads for the run starter (<see cref="IPipelineOffers"/>) and lists, adds
/// and removes for the routes (<see cref="IPipelineOfferService"/>). A pipeline is offered when an offer of the whole tenant, of the person or of one of the roles stands; none stands, none is assumed.
/// </summary>
public sealed class PipelineOffers : IPipelineOffers, IPipelineOfferService
{
    private const string PathName = "pipe";
    private const string ContainerName = "PipelineOffer";

    private readonly IConfigurationGatewayProvider _gateways;
    private readonly IPipelineConfigurationProvider _pipelines;
    private readonly IPipelineChangeRight _changeRight;
    private readonly ILogger<PipelineOffers> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineOffers"/> class.</summary>
    /// <param name="gateways">Gives the platform's configuration gateway.</param>
    /// <param name="pipelines">Finds a pipeline, so an offer is never made for one that does not exist.</param>
    /// <param name="changeRight">Judges who may change a pipeline.</param>
    /// <param name="logger">The logger.</param>
    public PipelineOffers(IConfigurationGatewayProvider gateways, IPipelineConfigurationProvider pipelines, IPipelineChangeRight changeRight, ILogger<PipelineOffers>? logger = null)
    {
        _gateways = gateways;
        _pipelines = pipelines;
        _changeRight = changeRight;
        _logger = logger ?? NullLogger<PipelineOffers>.Instance;
    }

    private static DataStoreTarget Target => new(PlatformConnection.Name, PathName, ContainerName);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> IsOffered(Guid pipelineId, Guid? personId, IReadOnlyCollection<string> roles, CancellationToken cancellationToken = default)
    {
        var offers = await Read(pipelineId, cancellationToken).ConfigureAwait(false);
        return !offers.HasSucceeded(out var offersValue) || offersValue is null
            ? offers.PassUp<bool>()
            : Result<bool>.Succeeded(offersValue.Any(offer =>
                (offer.PersonId is null && string.IsNullOrEmpty(offer.RoleName))
                || (personId is { } person && offer.PersonId == person)
                || (!string.IsNullOrEmpty(offer.RoleName) && roles.Contains(offer.RoleName, StringComparer.OrdinalIgnoreCase))));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<PipelineOffer>>> List(Guid pipelineId, CancellationToken cancellationToken = default)
    {
        var exists = await Exists(pipelineId, cancellationToken).ConfigureAwait(false);
        if (!exists.IsSuccess)
        {
            return exists.PassUp<IReadOnlyList<PipelineOffer>>();
        }

        var offers = await Read(pipelineId, cancellationToken).ConfigureAwait(false);
        return !offers.HasSucceeded(out var offersValue) || offersValue is null
            ? offers.PassUp<IReadOnlyList<PipelineOffer>>()
            : Result<IReadOnlyList<PipelineOffer>>.Succeeded([.. offersValue.Select(Of)]);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PipelineOffer>> Add(Guid pipelineId, Guid? personId, string? roleName, CancellationToken cancellationToken = default)
    {
        var role = string.IsNullOrWhiteSpace(roleName) ? null : roleName.Trim();
        if (personId is not null && role is not null)
        {
            return Failure.From(PipelineOfferLog<PipelineOffers>.NamesPersonAndRole(_logger, pipelineId));
        }

        var changeable = await MayChange(pipelineId, cancellationToken).ConfigureAwait(false);
        if (!changeable.IsSuccess)
        {
            return changeable.PassUp<PipelineOffer>();
        }

        var offers = await Read(pipelineId, cancellationToken).ConfigureAwait(false);
        if (!offers.HasSucceeded(out var offersValue) || offersValue is null)
        {
            return offers.PassUp<PipelineOffer>();
        }

        if (offersValue.Any(offer => offer.PersonId == personId && string.Equals(offer.RoleName ?? string.Empty, role ?? string.Empty, StringComparison.OrdinalIgnoreCase)))
        {
            return Failure.From(PipelineOfferLog<PipelineOffers>.AlreadyStands(_logger, pipelineId, To(personId, role)));
        }

        var row = new PipelineOfferRecord { PipelineId = pipelineId, PersonId = personId, RoleName = role };
        var saved = await Gateway().Execute<ConfigurationWriteResult>(new ConfigurationSaveCommand<PipelineOfferRecord>(row, replacesCurrent: true), Target, cancellationToken).ConfigureAwait(false);
        if (saved.IsCancelled)
        {
            return saved.PassUp<PipelineOffer>();
        }

        return saved.IsFailure
            ? Failure.Combine([Failure.From(PipelineOfferLog<PipelineOffers>.NotWritten(_logger, pipelineId, saved.CurrentMessage)), saved.PassUp()])
            : Result<PipelineOffer>.Succeeded(Of(row));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Remove(Guid pipelineId, Guid offerId, CancellationToken cancellationToken = default)
    {
        var changeable = await MayChange(pipelineId, cancellationToken).ConfigureAwait(false);
        if (!changeable.IsSuccess)
        {
            return changeable;
        }

        var offers = await Read(pipelineId, cancellationToken).ConfigureAwait(false);
        if (!offers.HasSucceeded(out var offersValue) || offersValue is null)
        {
            return offers.PassUp();
        }

        return offersValue.Any(offer => offer.Id == offerId)
            ? await Retire(pipelineId, offerId, cancellationToken).ConfigureAwait(false)
            : Failure.From(PipelineOfferLog<PipelineOffers>.OfferNotFound(_logger, pipelineId, offerId));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RemoveAll(Guid pipelineId, CancellationToken cancellationToken = default)
    {
        var offers = await Read(pipelineId, cancellationToken).ConfigureAwait(false);
        if (!offers.HasSucceeded(out var offersValue) || offersValue is null)
        {
            return offers.PassUp();
        }

        foreach (var offer in offersValue)
        {
            var retired = await Retire(pipelineId, offer.Id, cancellationToken).ConfigureAwait(false);
            if (!retired.IsSuccess)
            {
                return retired;
            }
        }

        return Result.Succeeded();
    }

    private IDataGateway Gateway()
    {
        var found = _gateways.Get(PlatformConnection.Name);
        return found.HasSucceeded(out var foundValue) && foundValue is { } gateway
            ? gateway
            : throw new InvalidOperationException($"No configuration gateway is available for '{PlatformConnection.Name}'; it must be declared in the host's configurationSchema.json, with the table {PathName}.{ContainerName}.", new UnsuccessfulResultException(found.PassUp()));
    }

    // An offer is a part of the pipeline: who may change one is who may manage pipelines where it is owned (FDW-11040).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> MayChange(Guid pipelineId, CancellationToken ct)
    {
        var read = (await _pipelines.Get(pipelineId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false))
            .NoValueWhenMissing()
            .WhenAbsent(() => Failure.From(PipelineOfferLog<PipelineOffers>.PipelineNotFound(_logger, pipelineId)));
        return !read.HasSucceeded(out var readValue) || readValue is not { } pipeline
            ? read.PassUp()
            : await _changeRight.MayChange(pipelineId, pipeline.Name, [pipeline.Implementation], ct).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Exists(Guid pipelineId, CancellationToken ct)
    {
        return (await _pipelines.Get(pipelineId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false))
            .NoValueWhenMissing()
            .WhenAbsent(() => Failure.From(PipelineOfferLog<PipelineOffers>.PipelineNotFound(_logger, pipelineId)))
            .WithoutValue();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<PipelineOfferRecord>>> Read(Guid pipelineId, CancellationToken ct)
    {
        var rows = await Gateway().Execute<IEnumerable<PipelineOfferRecord>>(
            Query.From<PipelineOfferRecord>(PlatformConnection.Name, PathName, ContainerName).Where("PipelineId", pipelineId).Where("IsCurrent", true).Where("IsDeleted", false).Build(), ct)
            .ConfigureAwait(false);
        if (rows.IsCancelled)
        {
            return rows.PassUp<IReadOnlyList<PipelineOfferRecord>>();
        }

        return !rows.HasSucceeded(out var rowsValue) || rowsValue is null
            ? Failure.Combine([Failure.From(PipelineOfferLog<PipelineOffers>.NotRead(_logger, pipelineId, rows.CurrentMessage)), rows.PassUp()])
            : Result<IReadOnlyList<PipelineOfferRecord>>.Succeeded([.. rowsValue]);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Retire(Guid pipelineId, Guid offerId, CancellationToken ct)
    {
        var retired = await Gateway().Execute<ConfigurationWriteResult>(
            new ConfigurationRetireCommand((KeyTypeBase)KeyTypes.ByName("Logical"), [offerId], markDeleted: true), Target, ct).ConfigureAwait(false);
        if (retired.IsCancelled)
        {
            return retired.WithoutValue();
        }

        return retired.IsFailure ? Failure.Combine([Failure.From(PipelineOfferLog<PipelineOffers>.NotWritten(_logger, pipelineId, retired.CurrentMessage)), retired.PassUp()]) : Result.Succeeded();
    }

    private static PipelineOffer Of(PipelineOfferRecord row) => new() { Id = row.Id, PipelineId = row.PipelineId, PersonId = row.PersonId, RoleName = row.RoleName };

    private static string To(Guid? personId, string? role) => personId is { } person ? $"person {person}" : role is not null ? $"role {role}" : "the whole tenant";
}
