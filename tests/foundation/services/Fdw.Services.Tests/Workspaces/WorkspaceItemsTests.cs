using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Fdw.Tests.Workspaces;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>A workspace lists its items one type at a time: linked ones from its own rows, any other through the source its package registered.</summary>
[Collection(nameof(ServicesTestCollection))]
[Trait("Priority", "P0")]
[Trait("Category", "Workspaces")]
public sealed class WorkspaceItemsTests
{
    private sealed class Source(string itemType, params string[] names) : IWorkspaceItemSource
    {
        public List<WorkspaceItemsAsked> Asked { get; } = [];

        public string ItemType => itemType;

        public Task<IGenericResult<WorkspaceItemPage>> List(WorkspaceItemsAsked asked, CancellationToken cancellationToken = default)
        {
            Asked.Add(asked);
            return Task.FromResult<IGenericResult<WorkspaceItemPage>>(GenericResult<WorkspaceItemPage>.Success(
                WorkspaceItemPage.Of(names.Select(name => new WorkspaceItem(Guid.NewGuid(), name, itemType, null, default, asked.Rights)), asked)));
        }
    }

    private static WorkspaceItems Items(WorkspaceConfiguration workspace, WorkspaceAccessPolicy policy, params IWorkspaceItemSource[] sources)
    {
        var workspaces = new Mock<IWorkspaceConfigurationProvider>(MockBehavior.Strict);
        workspaces.Setup(w => w.Get("Quakes", It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IWorkspaceImplementationConfiguration>.Success(workspace));
        return new WorkspaceItems(workspaces.Object, policy, sources);
    }

    private static WorkspaceResourceConfiguration Linked(string itemType, string name, Guid? id = null, string relationship = "Owns") => new()
    {
        Id = Guid.NewGuid(), Name = name, ResourceType = itemType, ResourceId = id is { } same ? same : Guid.NewGuid(), Relationship = relationship,
    };

    private static Task<IGenericResult<WorkspaceItemPage>> Ask(WorkspaceItems items, string itemType, string? search = null, int skip = 0, int take = 50)
        => items.List("Quakes", new WorkspaceItemsQuery(itemType, search, skip, take), TestContext.Current.CancellationToken);

    [Fact]
    public async Task LinkedItemsComeFromTheWorkspacesRowsByNameWithThePartsOfTheTypeAndEachOnce()
    {
        var workspace = CallerInWorkspace.Workspace("Consumer");
        var twice = Guid.NewGuid();
        workspace.Resources =
        [
            Linked("DataStore", "Sales"), Linked("DataContainer", "Acme"), Linked("DataSet", "Trades"), Linked("DataStore", "Beta", twice), Linked("DataStore", "Beta", twice, "Uses"),
        ];

        var listed = await Ask(Items(workspace, CallerInWorkspace.Policy()), "DataStore");

        listed.IsSuccess.ShouldBeTrue(listed.CurrentMessage);
        listed.Value!.Items.Select(item => (item.Name, item.ItemType)).ShouldBe([("Acme", "DataContainer"), ("Beta", "DataStore"), ("Sales", "DataStore")]);
        listed.Value.Items.ShouldAllBe(item => item.Rights == new WorkspaceItemRights(true, true, false, false));
        listed.Value.HasMore.ShouldBeFalse();
    }

    [Fact]
    public async Task APageStopsAtWhatWasAskedForAndSaysThereIsMore()
    {
        var workspace = CallerInWorkspace.Workspace("Observer");
        workspace.Resources = [.. new[] { "A1", "A2", "A3", "B1" }.Select(name => Linked("DataSet", name))];
        var items = Items(workspace, CallerInWorkspace.Policy());

        var first = await Ask(items, "DataSet", "a", take: 2);
        var second = await Ask(items, "DataSet", "a", skip: 2, take: 2);

        first.Value!.Items.Select(item => item.Name).ShouldBe(["A1", "A2"]);
        first.Value.HasMore.ShouldBeTrue();
        second.Value!.Items.Select(item => item.Name).ShouldBe(["A3"]);
        second.Value.HasMore.ShouldBeFalse();
    }

    [Fact]
    public async Task ATypeOfAnotherPackageIsListedByItsOwnSourceWithTheCallersRights()
    {
        var source = new Source(TestMembersOnlyWorkspaceItemType.TypeName, "Plan");

        var listed = await Ask(Items(CallerInWorkspace.Workspace("Steward"), CallerInWorkspace.Policy(), source), TestMembersOnlyWorkspaceItemType.TypeName, "pl", 0, 7);

        listed.Value!.Items.ShouldHaveSingleItem().Name.ShouldBe("Plan");
        var asked = source.Asked.ShouldHaveSingleItem();
        (asked.Search, asked.Skip, asked.Take, asked.Rights).ShouldBe(("pl", 0, 7, WorkspaceItemRights.All));
    }

    [Fact]
    public async Task ACallerWhoMayNotViewTheTypeIsRefusedAndTheSourceIsNotAsked()
    {
        var source = new Source(TestMembersOnlyWorkspaceItemType.TypeName, "Plan");

        var listed = await Ask(Items(CallerInWorkspace.Workspace("Contributor"), CallerInWorkspace.Policy("*:*"), source), TestMembersOnlyWorkspaceItemType.TypeName);

        listed.Code.ShouldBeOfType<WorkspaceItemsNotVisibleCode>();
        source.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task AWorkspaceTheCallerHasNoPartInIsAnsweredAsOneThatIsNotThere()
        => WorkspaceAccessRefusals.Hides(await Ask(Items(CallerInWorkspace.Workspace(), CallerInWorkspace.Policy()), "DataSet")).ShouldBeTrue();

    [Fact]
    public async Task ATypeTheHostDoesNotHaveAndOneTheWorkspaceDoesNotHoldAreRefusedByTheirOwnCodes()
    {
        var workspace = CallerInWorkspace.Workspace("Steward");
        workspace.ItemTypes = [.. workspace.ItemTypes.Where(type => !string.Equals(type.Name, "Pipeline", StringComparison.Ordinal) && !string.Equals(type.Name, "DataSet", StringComparison.Ordinal))];
        var items = Items(workspace, CallerInWorkspace.Policy());

        (await Ask(items, "Spreadsheet")).Code.ShouldBeOfType<WorkspaceItemTypeUnknownCode>();
        (await Ask(items, "DataSet")).Code.ShouldBeOfType<WorkspaceItemTypeNotAllowedCode>();
    }

    [Fact]
    public void AHostIsRefusedWhenATypeAndItsSourcesDoNotAgree()
    {
        var types = WorkspaceItemTypes.All().ToList();
        string[] all = [.. types.Where(type => type.Listing.ReadByOwnSource).Select(type => type.Name)];
        all.ShouldContain("Document");

        WorkspaceItemSources.Check(types, all, NullLogger.Instance).IsSuccess.ShouldBeTrue();
        WorkspaceItemSources.Check(types, [], NullLogger.Instance).Code.ShouldBeOfType<WorkspaceItemSourceInvalidCode>();
        WorkspaceItemSources.Check(types, [.. all, "Document"], NullLogger.Instance).Code.ShouldBeOfType<WorkspaceItemSourceInvalidCode>();
        WorkspaceItemSources.Check(types, [.. all, "DataSet"], NullLogger.Instance).Code.ShouldBeOfType<WorkspaceItemSourceInvalidCode>();
        WorkspaceItemSources.Check(types, [.. all, "Spreadsheet"], NullLogger.Instance).Code.ShouldBeOfType<WorkspaceItemSourceInvalidCode>();
        var withoutStores = types.Where(type => !string.Equals(type.Name, "DataStore", StringComparison.Ordinal)).ToList();
        WorkspaceItemSources.Check(withoutStores, all, NullLogger.Instance).CurrentMessage.ShouldNotBeNull().ShouldContain("DataStore");
    }
}
