using System;
using System.Threading;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Moq;

namespace Fdw.Services.Data.Tests;

/// <summary>States whose the members of a configuration provider's double are, as the framework's own providers do.</summary>
internal static class DataSetOwnerDoubles
{
    /// <summary>Makes every member of the double belong to one tenant.</summary>
    /// <param name="provider">The double, before its object is taken.</param>
    /// <param name="tenant">The owner.</param>
    /// <returns>The double.</returns>
    public static Mock<IDataSetConfigurationProvider> OwnedBy(this Mock<IDataSetConfigurationProvider> provider, Guid tenant)
    {
        provider.As<IDomainConfigurationProvider>()
            .Setup(members => members.TenantOf(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid>.Succeeded(tenant));
        return provider;
    }
}
