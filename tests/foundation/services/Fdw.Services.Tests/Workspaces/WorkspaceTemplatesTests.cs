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

/// <summary>Which template a workspace is made from, what it gives, and what a tenant may save.</summary>
[Collection(nameof(ServicesTestCollection))]
[Trait("Priority", "P0")]
[Trait("Category", "Workspaces")]
public sealed class WorkspaceTemplatesTests
{
    private static readonly Guid Acme = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();

    private static WorkspaceTemplates Templates(string? limit, params WorkspaceTemplateConfiguration[] templates)
        => new(WorkspaceTemplateDoubles.Reading(templates), WorkspaceTemplateDoubles.Limit(limit));

    private static Task<Result<IWorkspaceTemplateImplementationConfiguration>> Choose(WorkspaceTemplates templates, string? name, bool offeredOnly = true)
        => templates.Choose(new WorkspaceTemplateRequest("Quakes", Acme, name, offeredOnly), TestContext.Current.CancellationToken);

    private static StatedTemplate Stated(string name, bool isDefault = false, IReadOnlyList<string>? itemTypes = null, params StatedRole[] roles)
        => new(name, "Room", "Rooms", IsOffered: true, isDefault, HoldsDevelopmentWork: false, AcceptsPromotions: true, itemTypes is null ? ["DataSet"] : itemTypes, roles);

    [Fact]
    public async Task ATenantHasItsOwnTemplatesAndTheSharedOnesAndNeverAnothersEvenWhenEveryRowIsRead()
    {
        var own = WorkspaceTemplateDoubles.Template("Data", tenant: Acme);
        var templates = Templates(null, WorkspaceTemplateDoubles.Template("Data"), WorkspaceTemplateDoubles.Template("Chat"), own, WorkspaceTemplateDoubles.Template("Secret", tenant: Other));

        var listed = (await templates.Of(Acme, TestContext.Current.CancellationToken)).ShouldHaveSucceeded();

        listed.Select(template => template.Name).ShouldBe(["Chat", "Data"]);
        listed[1].ShouldBeSameAs(own);
        (await Choose(templates, "Secret")).Code.ShouldBeOfType<WorkspaceTemplateUnknownCode>();
    }

    [Fact]
    public async Task ARequestThatNamesNoneGetsTheTenantsDefaultBeforeTheSharedOne()
    {
        var shared = WorkspaceTemplateDoubles.Template("Data", isDefault: true);
        var own = WorkspaceTemplateDoubles.Template("Acme", isDefault: true, tenant: Acme);

        (await Choose(Templates(null, shared, own), null)).ShouldHaveSucceeded().ShouldBeSameAs(own);
        (await Choose(Templates(null, shared), " ")).ShouldHaveSucceeded().ShouldBeSameAs(shared);
    }

    [Fact]
    public async Task WithNoDefaultOrTwoTheRequestIsRefusedAndNoneIsGuessed()
    {
        (await Choose(Templates(null, WorkspaceTemplateDoubles.Template("Data")), null)).Code.ShouldBeOfType<WorkspaceTemplateDefaultUnclearCode>();
        (await Choose(Templates(null, WorkspaceTemplateDoubles.Template("A", true), WorkspaceTemplateDoubles.Template("B", true)), null)).Code
            .ShouldBeOfType<WorkspaceTemplateDefaultUnclearCode>();
    }

    [Fact]
    public async Task ATemplateThatIsNotOfferedIsForThePlatformAndNotForAPerson()
    {
        var templates = Templates(null, WorkspaceTemplateDoubles.Template("Private", isOffered: false));

        (await Choose(templates, "Private")).Code.ShouldBeOfType<WorkspaceTemplateUnknownCode>();
        (await Choose(templates, "Private", offeredOnly: false)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task ATemplateThatGoesBeyondTheTenantsLimitIsRefused()
    {
        var template = WorkspaceTemplateDoubles.Template("Data", itemTypes: ["DataSet", "Pipeline"]);

        var refused = await Choose(Templates("DataSet, Document", template), "Data");

        refused.Code.ShouldBeOfType<WorkspaceItemTypeOutsideTenantLimitCode>();
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain("Pipeline");
        (await Choose(Templates("Pipeline,DataSet", template), "Data")).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void AWorkspaceGetsItsOwnCopySoAChangeOfTheTemplateChangesNoWorkspace()
    {
        var template = WorkspaceTemplateDoubles.Template("Data", itemTypes: ["DataSet", "Document"]);
        var workspace = new WorkspaceConfiguration();

        Templates(null, template).Apply(template, workspace);

        workspace.AcceptsPromotions.ShouldBeTrue();
        workspace.HoldsDevelopmentWork.ShouldBeFalse();
        workspace.ItemTypes.Select(type => type.Name).ShouldBe(["DataSet", "Document"]);
        workspace.Roles.Select(role => (role.Name, role.Rank, role.MayChangeWorkspace)).ShouldBe([("Contributor", 30, true), ("Consumer", 20, false), ("Observer", 10, false)]);
        workspace.RoleRights.Count.ShouldBe(3);
        workspace.ItemTypes.Select(type => type.Id).Intersect(template.ItemTypes.Select(type => type.Id)).ShouldBeEmpty();
        workspace.Roles.Select(role => role.Id).Intersect(template.Roles.Select(role => role.Id)).ShouldBeEmpty();
        template.Roles[0].Rank = 1;
        workspace.Roles[0].Rank.ShouldBe(30);
    }

    [Fact]
    public async Task ASharedTemplateIsNotChangedByATenantThatSavesOneOfItsName()
    {
        var shared = WorkspaceTemplateDoubles.Template("Data");
        var provider = WorkspaceTemplateDoubles.Provider(shared);
        var templates = new WorkspaceTemplates(provider.Object, WorkspaceTemplateDoubles.Limit(null));

        var saved = await templates.Save(Acme, Stated("Data"), TestContext.Current.CancellationToken);
        var removed = await templates.Remove(Acme, "Data", TestContext.Current.CancellationToken);

        var mine = saved.ShouldHaveSucceeded();
        mine.TenantId.ShouldBe(Acme);
        mine.Id.ShouldNotBe(shared.Id);
        removed.Code.ShouldBeOfType<WorkspaceTemplateNotFoundCode>();
        provider.Verify(p => p.Create(It.IsAny<IWorkspaceTemplateImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), "Data", It.IsAny<CancellationToken>()), Times.Once);
        provider.Verify(p => p.Delete(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ASaveOfATemplateTheTenantHasKeepsTheIdsOfTheRowsThatStay()
    {
        var own = WorkspaceTemplateDoubles.Template("Data", tenant: Acme, itemTypes: ["DataSet", "Pipeline"]);
        var (dataSet, consumer) = (own.ItemTypes[0].Id, own.Roles[1].Id);
        var templates = Templates(null, own);

        var saved = await templates.Save(
            Acme, Stated("Data", itemTypes: ["DataSet", "Document"], roles: new StatedRole("Consumer", 25, false, false, [new StatedRoleRight("DataSet", WorkspaceItemRights.All)])),
            TestContext.Current.CancellationToken);

        saved.ShouldHaveSucceeded().ShouldBeSameAs(own);
        own.ItemTypes.Select(type => type.Name).ShouldBe(["DataSet", "Document"]);
        own.ItemTypes[0].Id.ShouldBe(dataSet);
        own.Roles.ShouldHaveSingleItem().ShouldSatisfyAllConditions(role => role.Id.ShouldBe(consumer), role => role.Rank.ShouldBe(25));
        own.RoleRights.ShouldHaveSingleItem().ItemType.ShouldBe("DataSet");
    }

    [Fact]
    public async Task ATenantHasOneDefaultOfItsOwn()
    {
        var templates = Templates(null, WorkspaceTemplateDoubles.Template("Data", isDefault: true), WorkspaceTemplateDoubles.Template("Acme", isDefault: true, tenant: Acme));

        (await templates.Save(Acme, Stated("Second", isDefault: true), TestContext.Current.CancellationToken)).Code.ShouldBeOfType<WorkspaceTemplateDefaultTakenCode>();
        (await templates.Save(Acme, Stated("Acme", isDefault: true), TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        (await templates.Save(Other, Stated("Second", isDefault: true), TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task ATemplateIsRefusedForAnItemTypeOrARoleAWorkspaceCouldNotHave()
    {
        var templates = Templates(null);
        var ct = TestContext.Current.CancellationToken;

        (await templates.Save(Acme, Stated(" "), ct)).Code.ShouldBeOfType<WorkspaceTemplateInvalidCode>();
        (await templates.Save(Acme, Stated("T", itemTypes: ["Spreadsheet"]), ct)).Code.ShouldBeOfType<WorkspaceItemTypeUnknownCode>();
        (await templates.Save(Acme, Stated("T", itemTypes: ["DataPath"]), ct)).Code.ShouldBeOfType<WorkspaceItemTypeStatedWronglyCode>();
        (await templates.Save(Acme, Stated("T", itemTypes: ["DataSet", "DataSet"]), ct)).Code.ShouldBeOfType<WorkspaceItemTypeStatedWronglyCode>();
        (await templates.Save(Acme, Stated("T", roles: new StatedRole("steward", 5, false, false, [])), ct)).Code.ShouldBeOfType<WorkspaceRoleInvalidCode>();
        (await templates.Save(Acme, Stated("T", roles: [new StatedRole("Reader", 5, false, false, []), new StatedRole("reader", 6, false, false, [])]), ct)).Code
            .ShouldBeOfType<WorkspaceRoleInvalidCode>();
    }
}
