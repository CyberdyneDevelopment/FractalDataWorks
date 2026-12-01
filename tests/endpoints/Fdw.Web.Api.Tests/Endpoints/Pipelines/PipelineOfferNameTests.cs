using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Pipelines.Endpoints;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.Api.Tests.Endpoints.Pipelines;

/// <summary>
/// FDW-8022: the list of a pipeline's offers says who an offer to a person is to. The person's account name is shown to a caller who may read users, in one read for the whole list; otherwise the answer says why
/// there is no name, and never puts the id where the name belongs. An offer to a role or to the whole tenant says neither.
/// </summary>
public sealed class PipelineOfferNameTests
{
    private static readonly Guid Pipeline = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid Seen = Guid.Parse("55555555-0000-0000-0000-000000000005");
    private static readonly Guid Unseen = Guid.Parse("66666666-0000-0000-0000-000000000006");

    private readonly Mock<IPipelineOfferService> _offers = new(MockBehavior.Strict);
    private readonly Mock<IUserConfigurationProvider> _users = new(MockBehavior.Strict);
    private readonly Mock<IAuthorizationService> _authorization = new(MockBehavior.Strict);

    private sealed class Probe(IPipelineOfferService offers, IUserConfigurationProvider users, IAuthorizationService authorization)
        : ListPipelineOffersEndpointBase(NullLogger.Instance, offers, users, authorization);

    private void Offers(params PipelineOffer[] offers) =>
        _offers.Setup(o => o.List(Pipeline, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IReadOnlyList<PipelineOffer>>.Success(offers));

    private void MayReadUsers(bool may) =>
        _authorization.Setup(a => a.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object?>(), "users:read")).ReturnsAsync(may ? AuthorizationResult.Success() : AuthorizationResult.Failed());

    private void UsersRead(IGenericResult<IReadOnlyList<UserDomainConfiguration>> answered) =>
        _users.As<IDomainRecordProvider<UserDomainConfiguration>>()
            .Setup(u => u.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(answered);

    private async Task<Probe> List()
    {
        var endpoint = Factory.Create<Probe>(_offers.Object, _users.Object, _authorization.Object);
        await endpoint.HandleAsync(new PipelineOffersRequest { PipelineId = Pipeline }, TestContext.Current.CancellationToken);
        return endpoint;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task EachPersonOfferSaysTheNameOrThatThePersonIsNotVisibleFromOneReadAndOtherOffersSayNeither()
    {
        Offers(
            new PipelineOffer { PersonId = Seen },
            new PipelineOffer { PersonId = Unseen },
            new PipelineOffer { RoleName = "Analyst" },
            new PipelineOffer());
        MayReadUsers(true);
        UsersRead(GenericResult<IReadOnlyList<UserDomainConfiguration>>.Success([new UserDomainConfiguration { Id = Seen, Name = "pat" }]));

        var endpoint = await List();

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        var offers = endpoint.Response;
        (offers[0].PersonName, offers[0].PersonNameState, offers[0].PersonId).ShouldBe(("pat", "Shown", Seen));
        (offers[1].PersonName, offers[1].PersonNameState, offers[1].PersonId).ShouldBe(((string?)null, "NotVisible", Unseen));
        (offers[2].PersonName, offers[2].PersonNameState, offers[2].RoleName).ShouldBe(((string?)null, (string?)null, "Analyst"));
        (offers[3].PersonName, offers[3].PersonNameState).ShouldBe(((string?)null, (string?)null));
        _users.As<IDomainRecordProvider<UserDomainConfiguration>>().Verify(
            u => u.Get(It.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { Seen, Unseen })), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACallerWhoMayNotReadUsersGetsNoNameAndNoUserIsRead()
    {
        Offers(new PipelineOffer { PersonId = Seen });
        MayReadUsers(false);

        var endpoint = await List();

        var offer = endpoint.Response.ShouldHaveSingleItem();
        offer.PersonName.ShouldBeNull();
        offer.PersonNameState.ShouldBe("NotPermitted");
        _users.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Api")]
    public async Task AListWithNoPersonOfferAsksAndReadsNothing()
    {
        Offers(new PipelineOffer { RoleName = "Analyst" });

        var endpoint = await List();

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        _authorization.VerifyNoOtherCalls();
        _users.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Api")]
    public async Task UsersThatCannotBeReadRefuseTheListAndNoPersonIsTakenAsNotVisible()
    {
        Offers(new PipelineOffer { PersonId = Seen });
        MayReadUsers(true);
        UsersRead(GenericResult<IReadOnlyList<UserDomainConfiguration>>.Failure(new GenericMessage("the users are away")));

        var endpoint = await List();

        endpoint.HttpContext.Response.StatusCode.ShouldBe(502);
    }
}
