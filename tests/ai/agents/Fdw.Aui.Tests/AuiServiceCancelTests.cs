using Fdw.Aui.Models;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Aui.Tests;

/// <summary>
/// FDW-6830: a provider that fails is left out of the manifest, but a provider whose read was cancelled is not a failure to leave out: the cancel is
/// passed up whole and no partial manifest is answered.
/// </summary>
public sealed class AuiServiceCancelTests
{
    [Fact]
    public async Task AProviderWhoseManifestReadWasCancelledPassesTheCancelUp()
    {
        var provider = new Mock<IAuiProvider>(MockBehavior.Strict);
        provider.Setup(p => p.GetAuiManifest(It.IsAny<Guid>(), "/orders", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<AuiManifest>());
        var service = new AuiService([provider.Object], NullLogger<AuiService>.Instance);

        var result = await service.GetManifest(Guid.NewGuid(), "/orders", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }
}
