using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Workspaces;
using Moq;

namespace Fdw.Services.Data.Tests.Ownership;

/// <summary>The set reads the ownership service makes, answered for the tests of it.</summary>
internal static class OwnershipDoubles
{
    /// <summary>The name every organization the double answers has.</summary>
    internal const string Organization = "Acme";

    /// <summary>An organization provider that has every organization asked for.</summary>
    /// <param name="read">Called at each read; null when the test does not count them.</param>
    internal static IOrganizationConfigurationProvider Organizations(Action? read = null)
    {
        var organizations = new Mock<IOrganizationConfigurationProvider>(MockBehavior.Strict);
        organizations.Setup(o => o.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Callback(() => read?.Invoke())
            .ReturnsAsync((IReadOnlyCollection<Guid> ids, int _, ConfigurationReadOptions _, CancellationToken _) => GenericResult<IReadOnlyList<IOrganizationImplementationConfiguration>>.Success(
                [.. ids.Select(id => Mock.Of<IOrganizationImplementationConfiguration>(o => o.Id == id && o.Name == Organization))]));
        return organizations.Object;
    }

    /// <summary>Answers the set read of workspaces from the ones given.</summary>
    internal static void HoldsWorkspaces(this Mock<IWorkspaceConfigurationProvider> provider, params IWorkspaceImplementationConfiguration[] held) =>
        provider.HoldsWorkspaces(null, held);

    /// <summary>Answers the set read of workspaces from the ones given, calling <paramref name="read"/> at each.</summary>
    internal static void HoldsWorkspaces(
        this Mock<IWorkspaceConfigurationProvider> provider, Action? read, params IWorkspaceImplementationConfiguration[] held) =>
        provider.Setup(p => p.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .Callback(() => read?.Invoke())
            .ReturnsAsync((IReadOnlyCollection<Guid> ids, int _, ConfigurationReadOptions _, CancellationToken _) =>
                GenericResult<IReadOnlyList<IWorkspaceImplementationConfiguration>>.Success([.. held.Where(workspace => ids.Contains(workspace.Id))]));
}
