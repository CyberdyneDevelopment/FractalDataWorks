using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Endpoints;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// The workspace list's selected page (FDW-8294): the selected ids are read first, access is decided on them, and only the page of the workspaces the caller
/// may view is composed. A damaged workspace (current, with no implementation row) fails only the page that shows it to a caller who may view it. The
/// provider and the access policy are stood in for; the composed read of a page is stood in for by one that fails on a damaged workspace in its window, as
/// the member page read does (SERVICES-91006).
/// </summary>
public sealed class WorkspaceListSelectionTests
{
    private static readonly Guid Alpha = Guid.Parse("82940000-0000-0000-0000-000000000001");
    private static readonly Guid Beta = Guid.Parse("82940000-0000-0000-0000-000000000002");
    private static readonly Guid Damaged = Guid.Parse("82940000-0000-0000-0000-000000000003");

    private readonly Mock<IWorkspaceConfigurationProvider> _provider = new();
    private readonly Mock<IWorkspaceAccessPolicy> _access = new();
    private readonly List<IReadOnlyList<Guid>> _composed = [];
    private readonly HashSet<Guid> _deleted = [];

    public WorkspaceListSelectionTests()
    {
        // The domain table holds alpha, beta and the damaged one, in name order; only alpha and beta have an implementation row.
        _provider.Setup(p => p.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ConfigurationPage<DomainConfiguration>>.Succeeded(Page<DomainConfiguration>(
                [Row(Alpha, "alpha"), Row(Beta, "beta"), Row(Damaged, "zz-damaged")])));
        _provider.Setup(p => p.Get(It.IsAny<IReadOnlyCollection<Guid>>(), ConfigurationLevels.Children, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> ids, int _, ConfigurationReadOptions _, CancellationToken _) =>
                Result<IReadOnlyList<IWorkspaceImplementationConfiguration>>.Succeeded([.. ids.Where(id => id != Damaged && !_deleted.Contains(id)).Select(Workspace)]));
        _provider.Setup(p => p.Get(It.IsAny<DomainQuery>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DomainQuery query, int _, ConfigurationReadOptions _, CancellationToken _) =>
            {
                var window = ((IEnumerable<object?>)((FilterCondition)query.Filter!.Root!).Value!).Cast<Guid>().ToList();
                _composed.Add(window);
                return window.Contains(Damaged)
                    ? Failure.From(new GenericMessage("SERVICES-91006 the damaged workspace has no implementation row"))
                    : Result<ConfigurationPage<IWorkspaceImplementationConfiguration>>.Succeeded(Page<IWorkspaceImplementationConfiguration>([.. window.Where(id => !_deleted.Contains(id)).Select(Workspace)]));
            });
    }

    private static DomainConfiguration Row(Guid id, string name) => new() { Id = id, Name = name, Domain = "Workspace", Implementation = WorkspaceConfigurationProvider.ImplementationName };

    private static WorkspaceConfiguration Workspace(Guid id) => new() { Id = id, Name = id.ToString() };

    private static ConfigurationPage<T> Page<T>(List<T> items) => new(0, items.Count, false, _ => Stream(items));

    private static async IAsyncEnumerable<T> Stream<T>(List<T> items)
    {
        foreach (var item in items)
            yield return item;

        await Task.CompletedTask.ConfigureAwait(false);
    }

    // The caller may view the damaged workspace only through a permission; the policy is asked about it with its id and name alone.
    private void TheCallerMayViewTheDamagedOne(bool views)
        => _access.Setup(a => a.MayView(It.Is<IWorkspaceImplementationConfiguration>(w => w.Id == Damaged), It.IsAny<CancellationToken>()))
            .ReturnsAsync(views
                ? Result.Succeeded()
                : Failure.From(WorkspacesResultCodes.ByName("WorkspaceNotVisible"), NullLogger.Instance, ResultDetails.Create("name", "zz-damaged")));

    private WorkspaceListSelection Selection(bool admitsTheWellFormed = true)
        => new(_provider.Object, _access.Object, (_, _) => ValueTask.FromResult(Result<bool>.Succeeded(admitsTheWellFormed)), NullLogger<WorkspaceListSelection>.Instance);

    private static async Task<List<IWorkspaceImplementationConfiguration>> Items(ConfigurationPage<IWorkspaceImplementationConfiguration> page)
    {
        var items = new List<IWorkspaceImplementationConfiguration>();
        await foreach (var item in page.Items)
            items.Add(item);
        return items;
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADamagedWorkspaceTheCallerMayNotViewDoesNotFailTheRequestAndIsNotCounted()
    {
        TheCallerMayViewTheDamagedOne(false);

        var page = await Selection().Page(null, new DomainSearch("a", FilterOperators.ByName("Contains")), 0, 5, true, ConfigurationLevels.Children, TestContext.Current.CancellationToken);

        page.HasSucceeded(out var pageValue).ShouldBeTrue(page.CurrentMessage);
        (await Items(pageValue!)).Select(w => w.Id).ShouldBe([Alpha, Beta]);
        pageValue!.Total.ShouldBe(2);
        _composed.ShouldHaveSingleItem().ShouldBe([Alpha, Beta]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADamagedWorkspaceTheCallerMayViewFailsThePageThatShowsIt()
    {
        TheCallerMayViewTheDamagedOne(true);

        var page = await Selection().Page(null, null, 0, 5, true, ConfigurationLevels.Children, TestContext.Current.CancellationToken);

        page.IsFailure.ShouldBeTrue();
        page.CurrentMessage.ShouldNotBeNull().ShouldContain("SERVICES-91006");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ADamagedWorkspaceOnAnotherPageDoesNotFailThisPageAndIsCountedAsViewable()
    {
        TheCallerMayViewTheDamagedOne(true);

        var page = await Selection().Page(null, null, 0, 2, true, ConfigurationLevels.Children, TestContext.Current.CancellationToken);

        page.HasSucceeded(out var pageValue).ShouldBeTrue(page.CurrentMessage);
        (await Items(pageValue!)).Select(w => w.Id).ShouldBe([Alpha, Beta]);
        pageValue!.HasMore.ShouldBeTrue();
        pageValue.Total.ShouldBe(3);
        _composed.ShouldHaveSingleItem().ShouldBe([Alpha, Beta]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task OnlyThePageOfTheWorkspacesTheCallerMayViewIsComposed()
    {
        TheCallerMayViewTheDamagedOne(false);

        var page = await Selection(admitsTheWellFormed: false).Page(null, null, 0, 5, true, ConfigurationLevels.Children, TestContext.Current.CancellationToken);

        page.HasSucceeded(out var pageValue).ShouldBeTrue(page.CurrentMessage);
        (await Items(pageValue!)).ShouldBeEmpty();
        pageValue!.Total.ShouldBe(0);
        _composed.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AWorkspaceDeletedBetweenTheReadsIsLeftOutOfThePageAndTheTotal()
    {
        TheCallerMayViewTheDamagedOne(false);
        _access.Setup(a => a.MayView(It.Is<IWorkspaceImplementationConfiguration>(w => w.Id == Beta), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        _deleted.Add(Beta);

        var page = await Selection().Page(null, null, 0, 5, true, ConfigurationLevels.Children, TestContext.Current.CancellationToken);

        page.HasSucceeded(out var pageValue).ShouldBeTrue(page.CurrentMessage);
        (await Items(pageValue!)).Select(w => w.Id).ShouldBe([Alpha]);
        pageValue!.Total.ShouldBe(1);
    }

    // FDW-7475: a cancelled view check carries no undetermined code, so reading anything but that code as "no" left the workspace out of the list.
    [Fact]
    [Trait("Priority", "P0")]
    public async Task ACancelledViewCheckOfAWorkspaceWithNoImplementationRowPassesUpAndIsNotAShorterList()
    {
        _access.Setup(a => a.MayView(It.Is<IWorkspaceImplementationConfiguration>(w => w.Id == Damaged), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult());

        var page = await Selection().Page(null, null, 0, 5, true, ConfigurationLevels.Children, TestContext.Current.CancellationToken);

        page.IsCancelled.ShouldBeTrue();
        _composed.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AnAccessDecisionThatCannotBeMadeEndsTheRequest()
    {
        _access.Setup(a => a.MayView(It.Is<IWorkspaceImplementationConfiguration>(w => w.Id == Damaged), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(WorkspacesResultCodes.ByName("WorkspaceAccessUndetermined"), NullLogger.Instance, ResultDetails.Create("name", "zz-damaged")));

        var page = await Selection().Page(null, null, 0, 5, true, ConfigurationLevels.Children, TestContext.Current.CancellationToken);

        page.IsFailure.ShouldBeTrue();
        _composed.ShouldBeEmpty();
    }
}
