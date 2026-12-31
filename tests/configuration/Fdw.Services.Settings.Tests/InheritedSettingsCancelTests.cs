using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.Settings.Configuration;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Services.Descriptions.Abstractions;

namespace Fdw.Services.Settings.Tests;

/// <summary>
/// FDW-6830: a layer of settings whose read was cancelled is not a layer that could not be read; the list passes the cancel up whole.
/// </summary>
public sealed class InheritedSettingsCancelTests
{
    [Fact]
    public async Task ACancelledPlatformReadPassesUpAsCancelled()
    {
        var server = new Mock<IServerSettingConfigurationProvider>();
        server.Setup(s => s.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IReadOnlyList<IServerSettingImplementationConfiguration>>());
        var settings = new InheritedSettings(
            server.Object,
            Mock.Of<ITenantSettingConfigurationProvider>(),
            Mock.Of<IOrganizationSettingConfigurationProvider>(),
            Mock.Of<IOrganizationScope>(),
            // The cancelled server read answers before any description is read (FDW-6208 added the reader).
            new Mock<IDescriptionReader>(MockBehavior.Strict).Object,
            null);

        var listed = await settings.List(SettingScope.ForPlatform(), TestContext.Current.CancellationToken);

        listed.IsFailure.ShouldBeFalse();
        listed.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }
}
