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
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Tests.Workspaces;

/// <summary>A caller, and the real access policy that decides for them.</summary>
internal static class CallerInWorkspace
{
    internal static readonly Guid Id = Guid.NewGuid();

    /// <summary>The access policy for a caller with these platform permissions and no platform role.</summary>
    internal static WorkspaceAccessPolicy Policy(params string[] permissions)
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.UserId).Returns(Id.ToString());
        caller.SetupGet(c => c.Roles).Returns([]);
        caller.SetupGet(c => c.Permissions).Returns(permissions);
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(caller.Object);
        var roles = new Mock<IRoleConfigurationProvider>();
        roles.Setup(r => r.Get(It.IsAny<int>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IReadOnlyList<IRoleImplementationConfiguration>>.Success([]));
        return new WorkspaceAccessPolicy(accessor.Object, roles.Object, Mock.Of<IDataSetConfigurationProvider>());
    }

    /// <summary>A private workspace with the Data contents, in which the caller holds a role; none for a caller with no part in it.</summary>
    internal static WorkspaceConfiguration Workspace(string? role = null, string visibility = "Private") => new WorkspaceConfiguration
    {
        Id = Guid.NewGuid(),
        Name = "Quakes",
        Domain = "Workspace",
        Implementation = WorkspaceConfigurationProvider.ImplementationName,
        TenantId = Guid.NewGuid(),
        OwnerUserId = Guid.NewGuid(),
        Status = "Active",
        Visibility = visibility,
        Members = role is null ? [] : [Member(Id, role)],
    }.WithDataContents();

    internal static WorkspaceMemberConfiguration Member(Guid user, string role) => new()
    {
        Id = Guid.NewGuid(), Name = $"User:{user}", SubjectType = "User", SubjectId = user, MemberRole = role, State = "Active",
    };
}
