using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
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
    // Typed by the base both providers share: a placed member (TestPlacedRootDomainProvider) and one that also states its link kinds (TestLinkedPlacedRootDomainProvider).
    private DomainConfigurationProviderBase<ITestRootImplementationConfiguration>? _domain;
    private OrderedPlacement? _noted;
    private Result? _deleted;

    [Given("a stored member that needs no placement, on a host that registers no placement")]
    public void AVariationWithoutPlacement() => Stored(needs: false, registered: false);

    [Given("a stored member that needs placement, on a host that registers no placement")]
    public void APlacedMemberWithoutPlacement() => Stored(needs: true, registered: false);

    [Given("a stored member that needs no placement, on a host that registers a placement")]
    public void AVariationWithPlacement() => Stored(needs: false, registered: true);

    [Given("a stored member that needs placement, on a host that registers a placement")]
    public void APlacedMemberWithPlacement() => Stored(needs: true, registered: true);

    [Given("a stored member whose provider states the link kinds {string} and {string}, on a host that registers a placement")]
    public void AMemberWithLinkKinds(string first, string second) => Linked([first, second], refused: null);

    [Given("a stored member whose provider states the link kinds {string} and {string}, on a host whose placement refuses the kind {string}")]
    public void AMemberWithLinkKindsRefused(string first, string second, string refused) => Linked([first, second], refused);

    [When("the member is deleted")]
    public async Task TheMemberIsDeleted()
        => _deleted = await _domain.ShouldNotBeNull().Delete(_stored.ShouldNotBeNull().Id, TestContext.Current.CancellationToken);

    [Then("the delete succeeds and its unit commits")]
    public void TheDeleteSucceeds()
    {
        _deleted.ShouldNotBeNull().IsSuccess.ShouldBeTrue(_deleted?.CurrentMessage);
        _gateway.ShouldNotBeNull().Transaction.Committed.ShouldBeTrue();
    }

    [Then("the placement was asked to take the member's links away once for each of {string} and {string}, after its rows were retired")]
    public void ThePlacementWasAskedForTwoKinds(string first, string second) => Asked([first, second]);

    [Then("the placement was asked to take the member's links away once for each of {string}, after its rows were retired")]
    public void ThePlacementWasAskedForOneKind(string kind) => Asked([kind]);

    // The member's rows were retired in the unit before the placement refused, so the unit going back is what keeps them.
    [Then("the delete fails and its unit rolls back")]
    public void TheDeleteFailsAndRollsBack()
    {
        _deleted.ShouldNotBeNull().IsFailure.ShouldBeTrue();
        _gateway.ShouldNotBeNull().Transaction.RolledBack.ShouldBeTrue();
        _gateway.Transaction.Committed.ShouldBeFalse();
    }

    [Then("the placement was asked once to take the member's links away, after its rows were retired")]
    public void ThePlacementWasAskedFirst()
    {
        var asked = _noted.ShouldNotBeNull().Unplaced.ShouldHaveSingleItem();
        asked.Request.Id.ShouldBe(_stored.ShouldNotBeNull().Id);
        var retires = _gateway.ShouldNotBeNull().Retires;
        retires.ShouldNotBeEmpty();
        asked.RetiredBefore.ShouldBe(retires.Count);
    }

    private void Asked(IReadOnlyList<string> kinds)
    {
        var asked = _noted.ShouldNotBeNull().Unplaced;
        asked.Select(a => a.Request.Kind).ShouldBe(kinds);
        var retires = _gateway.ShouldNotBeNull().Retires;
        retires.ShouldNotBeEmpty();
        asked.ShouldAllBe(a => a.Request.Id == _stored.ShouldNotBeNull().Id && a.RetiredBefore == retires.Count);
    }

    private void Linked(IReadOnlyList<string> kinds, string? refused)
    {
        _stored = RecursiveCascadeSaveTests.StoredMember();
        _gateway = RecursiveCascadeSaveTests.StoredAggregate(_stored);
        _noted = new OrderedPlacement(_gateway) { RefusedKind = refused };
        _domain = new RecursiveCascadeSaveTests.TestLinkedPlacedRootDomainProvider(RecursiveCascadeSaveTests.GatewayProviderFor(_gateway), _noted, kinds);
        _domain.Register("Default", RecursiveCascadeSaveTests.ImplementationProvider(_gateway));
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

        // A kind whose links the placement refuses to take away, or none.
        public string? RefusedKind { get; init; }

        public Task<Result> Place(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Succeeded());

        public Task<Result> Unplace(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        {
            Unplaced.Add((request, gateway.Retires.Count));
            return Task.FromResult(string.Equals(request.Kind, RefusedKind, StringComparison.Ordinal)
                ? Failure.From(new GenericMessage("the placement refuses this kind"))
                : Result.Succeeded());
        }

        public Task<Result<bool>> JudgeDefaultPlace(PlacementRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(Result<bool>.Succeeded(true));

        public Task<Result> Reown(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Succeeded());

        public Task<Result> Disown(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Succeeded());

        public Task<Result<Guid>> ResolvePlace(PlacementRequest request, string place, CancellationToken cancellationToken = default)
            => Task.FromResult(Result<Guid>.Succeeded(Guid.Empty));

        public Task<Result> PlaceIn(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Succeeded());

        public Task<Result<Fdw.Data.Abstractions.IFilterNode>> InWorkspace(IReadOnlyList<string> kinds, string workspace, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
