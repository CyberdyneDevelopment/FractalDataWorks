using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Workspaces;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.DataOwners;
using Fdw.Services.Data.Logging;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;

namespace Fdw.Services.Data.Endpoints.Tests.Bindings;

/// <summary>The steps of the owner a create and an update of a data set state (FDW-8785).</summary>
[Binding]
public sealed class DataSetOwnerWriteSteps
{
    private readonly Guid _caller = Guid.NewGuid();
    private readonly Guid _stated = Guid.NewGuid();
    private readonly Mock<IDataSetOwnerChecks> _checks = new(MockBehavior.Strict);
    private bool _refuses;
    private DataSetOwner? _storedBefore;
    private IDataSetImplementationConfiguration? _existing;
    private IGenericResult<DataSetOwner>? _created;
    private IGenericResult? _updated;

    private DefaultHttpContext Http()
    {
        _checks
            .Setup(c => c.Check(It.IsAny<string>(), It.IsAny<DataSetOwner>(), It.IsAny<DataSetOwner?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _refuses
                ? GenericResult.Failure(DataOptionRulesLog.OwnerNotFound(NullLogger.Instance, "Workspace", _stated.ToString("D")))
                : GenericResult.Success());
        return new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(_checks.Object).AddSingleton(Rights()).BuildServiceProvider(),
        };
    }

    // FDW-11065: the update also asks the service whether the caller may attach the data set to a new workspace owner; here the caller may.
    private static DataSetOwnerService Rights()
    {
        var workspaces = new Mock<IWorkspaceConfigurationProvider>(MockBehavior.Strict);
        workspaces.Setup(w => w.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IWorkspaceImplementationConfiguration>.Success(new WorkspaceConfiguration { Id = Guid.NewGuid(), Name = "Scouting" }));
        var access = new Mock<IWorkspaceAccessPolicy>(MockBehavior.Strict);
        access.Setup(a => a.MayAttachDataSet(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
        return new DataSetOwnerService(
            NullLogger<DataSetOwnerService>.Instance, workspaces.Object, access.Object, Mock.Of<IUserNames>(MockBehavior.Strict),
            Mock.Of<IAuthenticationContextAccessor>(MockBehavior.Strict));
    }

    [Given("a caller")]
    public void ACaller() => _caller.ShouldNotBe(Guid.Empty);

    [Given("the owner check passes")]
    public void TheCheckPasses() => _refuses = false;

    [Given("the owner check refuses")]
    public void TheCheckRefuses() => _refuses = true;

    // "stored", so the text is not DataSetOwnerSteps.ADataSetOwnedBy's: a step text is bound once in an assembly.
    [Given("^a stored Graph data set owned by a (User|Workspace)$")]
    public void AGraphOwnedBy(string kind)
    {
        var graph = new GraphDataSetConfiguration { Name = "Sales", Implementation = GraphDataSetConfiguration.ImplementationName };
        DataSetOwners.Set(graph, new DataSetOwner(kind, _stated));
        _existing = graph;
        _storedBefore = graph.OwnerOrNone();
    }

    [Given("a Scoped variation of a workspace")]
    public void AVariation()
    {
        _existing = new VariationDataSetConfiguration { Name = "Scoped", OwnerWorkspaceId = _stated };
        _storedBefore = _existing.OwnerOrNone();
    }

    [When("a data set is created stating no owner")]
    public async Task CreatedStatingNone()
        => _created = await DataSetOwnerRequests.OfCreate(null, "Sales", _caller, Http(), CancellationToken.None);

    [When("^a data set is created stating a (User|Workspace|Organization) owner$")]
    public async Task CreatedStating(string kind)
        => _created = await DataSetOwnerRequests.OfCreate(new DataSetOwnerPayload { Kind = kind, Id = _stated }, "Sales", _caller, Http(), CancellationToken.None);

    [When("^an update states a (User|Workspace|Organization) owner$")]
    public async Task UpdateStating(string kind)
        => _updated = await DataSetOwnerRequests.ApplyToUpdate(new DataSetOwnerPayload { Kind = kind, Id = Guid.NewGuid() }, _existing!, Http(), NullLogger.Instance, CancellationToken.None);

    [When("an update states no owner")]
    public async Task UpdateStatingNone()
        => _updated = await DataSetOwnerRequests.ApplyToUpdate(null, _existing!, Http(), NullLogger.Instance, CancellationToken.None);

    [Then("the data set is owned by the caller as a User")]
    public void OwnedByTheCaller()
    {
        _created!.IsSuccess.ShouldBeTrue();
        _created.Value.ShouldBe(DataSetOwner.OfUser(_caller));
    }

    [Then("^the data set is owned by that (User|Workspace|Organization)$")]
    public void OwnedByThat(string kind)
    {
        if (_created is not null)
        {
            _created.IsSuccess.ShouldBeTrue();
            _created.Value!.Kind.ShouldBe(kind);
            _created.Value.Id.ShouldBe(_stated);
            return;
        }

        _updated!.IsSuccess.ShouldBeTrue(_updated.CurrentMessage);
        _existing!.OwnerOrNone()!.Kind.ShouldBe(kind);
    }

    [Then("^the user owner is (stated|none)$")]
    public void TheUserOwner(string which)
    {
        var userOwner = _created is { } created ? created.Value!.Kind == "User" ? created.Value.Id : (Guid?)null : _existing!.OwnerUserId;
        if (which == "stated") userOwner.ShouldNotBeNull();
        else userOwner.ShouldBeNull();
    }

    [Then("the create is refused with the check's own code")]
    public void TheCreateIsRefused()
    {
        _created!.IsFailure.ShouldBeTrue();
        _created.Messages.ShouldContain(message => message.Code == "DATA-31688");
    }

    [Then("the update is refused with the check's own code")]
    public void TheUpdateIsRefused()
    {
        _updated!.IsFailure.ShouldBeTrue();
        _updated.Messages.ShouldContain(message => message.Code == "DATA-31688");
    }

    [Then("the update is refused with OwnerNotAccepted")]
    public void TheUpdateIsNotAccepted()
    {
        _updated!.IsFailure.ShouldBeTrue();
        _updated.Messages.ShouldNotBeEmpty();
    }

    [Then("^the data set is still owned by that (User|Workspace)$")]
    public void StillOwned(string kind)
    {
        var existing = _existing.ShouldNotBeNull("the scenario stored a data set before the update");
        existing.OwnerOrNone().ShouldBe(_storedBefore);
        existing.OwnerOrNone().ShouldNotBeNull("the data set was stored with an owner").Kind.ShouldBe(kind);
    }

    [Then("the check was given the stored owner")]
    public void TheCheckWasGivenTheStored()
        => _checks.Verify(c => c.Check("Sales", It.IsAny<DataSetOwner>(), _storedBefore, It.IsAny<CancellationToken>()), Times.Once);

    [Then("the owner is not checked")]
    public void NotChecked() => _checks.Invocations.Count(invocation => invocation.Method.Name == nameof(IDataSetOwnerChecks.Check)).ShouldBe(0);
}
