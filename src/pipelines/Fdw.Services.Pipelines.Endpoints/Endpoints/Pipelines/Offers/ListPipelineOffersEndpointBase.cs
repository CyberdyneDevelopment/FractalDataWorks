using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Users;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>The route that lists the offers of a pipeline (FDW-6135): which tenant, person or role may have a model start it through a variable.</summary>
public abstract class ListPipelineOffersEndpointBase : Endpoint<PipelineOffersRequest, List<PipelineOffer>>
{
    private readonly IPipelineOfferService _offers;
    private readonly PersonNames _people;

    /// <summary>Initializes a new instance of the <see cref="ListPipelineOffersEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="offers">Lists the offers.</param>
    /// <param name="users">Reads the persons offers are to.</param>
    /// <param name="authorization">Asks whether the caller may read users.</param>
    protected ListPipelineOffersEndpointBase(ILogger<ListPipelineOffersEndpointBase> logger, IPipelineOfferService offers, IUserConfigurationProvider users, IAuthorizationService authorization)
    {
        EndpointLogger = logger;
        _offers = offers;
        _people = new PersonNames(users, authorization, logger.ForOwner<PersonNames>());
    }

    /// <summary>Gets the logger.</summary>
    protected ILogger EndpointLogger { get; }

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/pipelines/{PipelineId}/offers");
#if DEVELOP
        AllowAnonymous();
#else
        // Why its own permission: deciding which pipelines a model may start is a different right from starting runs.
        Policies("pipelines:offer");
#endif
        Summary(s =>
        {
            s.Summary = "List the offers of a pipeline";
            s.Description = "The offers that stand for the pipeline in the caller's tenant: the whole tenant (no person and no role), a person, or a role. A pipeline that does not exist is refused. An offer to a person also says personName and personNameState: the name is shown to a caller who may read users (NotPermitted otherwise, NotVisible for a person the caller is not shown).";
        });
    }

    /// <inheritdoc />
    public override async Task HandleAsync(PipelineOffersRequest req, CancellationToken ct)
    {
        var listed = await _offers.List(req.PipelineId, ct).ConfigureAwait(false);
        if (!listed.HasSucceeded(out var listedValue) || listedValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(listed, HttpContext)).ConfigureAwait(false);
            return;
        }

        var people = await _people.Read([.. listedValue.Select(offer => offer.PersonId).OfType<Guid>()], User, ct).ConfigureAwait(false);
        if (!people.HasSucceeded(out var peopleValue) || peopleValue is not { } names)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(people, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync([.. listedValue.Select(offer => WithName(offer, names))], ct).ConfigureAwait(false);
    }

    private static PipelineOffer WithName(PipelineOffer offer, PersonNameLookup names)
    {
        if (offer.PersonId is { } person)
        {
            (offer.PersonName, offer.PersonNameState) = names.Of(person);
        }

        return offer;
    }
}
