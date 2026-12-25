using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.Workspaces;
using Moq;

namespace Fdw.Tests.Workspaces;

/// <summary>Templates and the tenant's limit on item types, as the tests of what is made from them state them.</summary>
internal static class WorkspaceTemplateDoubles
{
    /// <summary>A template with the Data roles, in the tenant every tenant shares unless one is named.</summary>
    internal static WorkspaceTemplateConfiguration Template(string name, bool isDefault = false, bool isOffered = true, Guid? tenant = null, params string[] itemTypes) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Domain = "WorkspaceTemplate",
        Implementation = WorkspaceTemplateConfigurationProvider.ImplementationName,
        SingularName = name,
        PluralName = name,
        IsDefault = isDefault,
        IsOffered = isOffered,
        AcceptsPromotions = true,
        TenantId = tenant is { } own ? own : PlatformTenants.GlobalTenant,
        ItemTypes = [.. (itemTypes.Length > 0 ? itemTypes : ["DataSet"]).Select(itemType => new WorkspaceTemplateItemTypeConfiguration { Id = Guid.NewGuid(), Name = itemType })],
        Roles = [.. DataWorkspaceContents.Roles().Select(role => new WorkspaceTemplateRoleConfiguration
        {
            Id = Guid.NewGuid(), Name = role.Name, Rank = role.Rank, MayChangeWorkspace = role.MayChangeWorkspace, MayManageMembers = role.MayManageMembers,
        })],
        RoleRights = [.. DataWorkspaceContents.RoleRights().Select(right => new WorkspaceTemplateRoleRightConfiguration
        {
            Id = Guid.NewGuid(), Name = right.Name, RoleName = right.RoleName, ItemType = right.ItemType,
            MayView = right.MayView, MayRead = right.MayRead, MayAdd = right.MayAdd, MayManage = right.MayManage,
        })],
    };

    /// <summary>A provider that reads these templates.</summary>
    internal static IWorkspaceTemplateConfigurationProvider Reading(params WorkspaceTemplateConfiguration[] templates) => Provider(templates).Object;

    /// <summary>A provider that reads these templates and takes every write.</summary>
    internal static Mock<IWorkspaceTemplateConfigurationProvider> Provider(params WorkspaceTemplateConfiguration[] templates)
    {
        var provider = new Mock<IWorkspaceTemplateConfigurationProvider>(MockBehavior.Strict);
        provider.Setup(p => p.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IWorkspaceTemplateImplementationConfiguration>>.Success([.. templates]));
        provider.Setup(p => p.Create(
                It.IsAny<IWorkspaceTemplateImplementationConfiguration>(), "WorkspaceTemplate", WorkspaceTemplateConfigurationProvider.ImplementationName, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
        provider.Setup(p => p.Update(
                It.IsAny<IWorkspaceTemplateImplementationConfiguration>(), "WorkspaceTemplate", WorkspaceTemplateConfigurationProvider.ImplementationName, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
        provider.Setup(p => p.Delete(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        return provider;
    }

    /// <summary>The settings, with the tenant's limit on item types; null when none is set.</summary>
    internal static IInheritedSettings Limit(string? allowed)
    {
        var settings = new Mock<IInheritedSettings>(MockBehavior.Strict);
        settings.Setup(s => s.InForce(It.IsAny<SettingScope>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<EffectiveSetting>>.Success(
                allowed is null ? [] : [new EffectiveSetting(SettingDefinitions.WorkspaceItemTypeLimit, "String", null, allowed, "Tenant", null)]));
        return settings.Object;
    }
}
