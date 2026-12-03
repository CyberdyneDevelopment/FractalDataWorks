using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Tests.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Steps;

/// <summary>
/// The steps of DeleteAndPlacement.feature (FDW-8470, DR-12806): a member is deleted through the domain provider base, over the recording store the
/// cascade tests use, with the placement a host without workspaces gets (<see cref="ConfigurationPlacementSource"/> over no registration) or one that
/// notes each request and how many of the member's rows were retired when it came.
/// </summary>
[Binding]
internal sealed class DeleteAndPlacementSteps
{
    private Fdw.Configuration.DomainConfiguration? _stored;
    private RecursiveCascadeSaveTests.RecordingGateway? _gateway;
    private RecursiveCascadeSaveTests.TestPlacedRootDomainProvider? _domain;
    private OrderedPlacement? _noted;
    private IGenericResult? _deleted;

    [Given("a stored member that needs no placement, on a host that registers no placement")]
    public void AVariationWithoutPlacement() => Stored(needs: false, registered: false);

    [Given("a stored member that needs placement, on a host that registers no placement")]
    public void APlacedMemberWithoutPlacement() => Stored(needs: true, registered: false);

    [Given("a stored member that needs no placement, on a host that registers a placement")]
    public void AVariationWithPlacement() => Stored(needs: false, registered: true);

    [When("the member is deleted")]
    public async Task TheMemberIsDeleted()
        => _deleted = await _domain.ShouldNotBeNull().Delete(_stored.ShouldNotBeNull().Id, TestContext.Current.CancellationToken);

    [Then("the delete succeeds and its unit commits")]
    public void TheDeleteSucceeds()
    {
        _deleted.ShouldNotBeNull().IsSuccess.ShouldBeTrue(_deleted.CurrentMessage);
        _gateway.ShouldNotBeNull().Transaction.Committed.ShouldBeTrue();
    }

    [Then("the placement was asked once to take the member's links away, before any of its rows was retired")]
    public void ThePlacementWasAskedFirst()
    {
        var asked = _noted.ShouldNotBeNull().Unplaced.ShouldHaveSingleItem();
        asked.Request.Id.ShouldBe(_stored.ShouldNotBeNull().Id);
        asked.RetiredBefore.ShouldBe(0);
        _gateway.ShouldNotBeNull().Retires.ShouldNotBeEmpty();
    }

    private void Stored(bool needs, bool registered)
    {
        _stored = RecursiveCascadeSaveTests.StoredMember();
        _gateway = RecursiveCascadeSaveTests.StoredAggregate(_stored);
        var services = new ServiceCollection();
        if (registered)
        {
            _noted = new OrderedPlacement(_gateway);
            services.AddSingleton<IConfigurationPlacement>(_noted);
        }

        _domain = new RecursiveCascadeSaveTests.TestPlacedRootDomainProvider(
            RecursiveCascadeSaveTests.GatewayProviderFor(_gateway), ConfigurationPlacementSource.From(services.BuildServiceProvider()), _ => needs);
        _domain.Register("Default", RecursiveCascadeSaveTests.ImplementationProvider(_gateway));
    }

    // A placement that notes each request to take links away, with how many of the member's rows the store had retired when it came.
    private sealed class OrderedPlacement(RecursiveCascadeSaveTests.RecordingGateway gateway) : IConfigurationPlacement
    {
        public List<(PlacementRequest Request, int RetiredBefore)> Unplaced { get; } = [];

        public Task<IGenericResult> Place(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
            => Task.FromResult(GenericResult.Success());

        public Task<IGenericResult> Unplace(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        {
            Unplaced.Add((request, gateway.Retires.Count));
            return Task.FromResult(GenericResult.Success());
        }
    }
}
