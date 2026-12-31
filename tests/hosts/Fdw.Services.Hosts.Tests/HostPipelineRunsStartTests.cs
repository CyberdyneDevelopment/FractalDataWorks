using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.Hosts.Configuration;
using Fdw.Services.Hosts.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Hosts.Tests;

/// <summary>
/// A host's PipelineRuns row, read when the host starts: the operational store it names and whether the host takes up queued runs. A missing row, a row that
/// names no store, or a read that fails, stops the host.
/// </summary>
public sealed class HostPipelineRunsStartTests
{
    private const string EtlHost = "FdwReference.Etl.Server";

    private readonly Mock<IPipelineRunsConfigurationProvider> _provider = new(MockBehavior.Strict);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task AHostWhoseRowNamesTheStoreKeepsItsRunsThereAndTakesUpBothRunModes()
    {
        RowIs(new HostPipelineRunsConfiguration { Name = EtlHost, OperationalConnection = "OpsDb", HostsRuns = true, HostsQueuedRuns = true });

        var read = await HostPipelineRunsStart.Read(_provider.Object, EtlHost, NullLogger<HostPipelineRunsStartTests>.Instance, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue();
        var runs = read.ShouldHaveSucceeded().ShouldNotBeNull();
        runs.HostName.ShouldBe(EtlHost);
        runs.OperationalConnection.ShouldBe("OpsDb");
        runs.HostsAtOnceRuns.ShouldBeTrue();
        runs.HostsQueuedRuns.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task AHostWhoseRowSaysNoQueuedRunsCarriesOutAtOnceRunsAndTakesUpNoQueuedRuns()
    {
        RowIs(new HostPipelineRunsConfiguration { Name = EtlHost, OperationalConnection = "OpsDb", HostsRuns = true, HostsQueuedRuns = false });

        var read = await HostPipelineRunsStart.Read(_provider.Object, EtlHost, NullLogger<HostPipelineRunsStartTests>.Instance, TestContext.Current.CancellationToken);

        var runs = read.ShouldHaveSucceeded().ShouldNotBeNull();
        runs.OperationalConnection.ShouldBe("OpsDb");
        runs.HostsAtOnceRuns.ShouldBeTrue();
        runs.HostsQueuedRuns.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task AHostWhoseRowSaysItCarriesOutNoRunsNamesItsStoreAndCarriesOutNone()
    {
        RowIs(new HostPipelineRunsConfiguration { Name = "FdwReferenceApi", OperationalConnection = "OpsDb", HostsRuns = false, HostsQueuedRuns = false });

        var read = await HostPipelineRunsStart.Read(_provider.Object, "FdwReferenceApi", NullLogger<HostPipelineRunsStartTests>.Instance, TestContext.Current.CancellationToken);

        var runs = read.ShouldHaveSucceeded().ShouldNotBeNull();
        runs.OperationalConnection.ShouldBe("OpsDb");
        runs.HostsAtOnceRuns.ShouldBeFalse();
        runs.HostsQueuedRuns.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task AHostWithNoRowStopsWithItsCode()
    {
        _provider.Setup(p => p.Get(EtlHost, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPipelineRunsImplementationConfiguration>.NoValue());
        _provider.Setup(p => p.HasRow(EtlHost, It.IsAny<CancellationToken>())).ReturnsAsync(Result<bool>.Succeeded(false));

        var read = await HostPipelineRunsStart.Read(_provider.Object, EtlHost, NullLogger<HostPipelineRunsStartTests>.Instance, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        var expected = HostPipelineRunsLog<HostPipelineRunsStartTests>.RowMissing(NullLogger<HostPipelineRunsStartTests>.Instance, EtlHost).Code;
        read.Messages.ShouldContain(message => message.Code == expected);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task ARowThatNamesNoStoreStopsTheHostWithItsCode()
    {
        RowIs(new HostPipelineRunsConfiguration { Name = EtlHost, OperationalConnection = " ", HostsQueuedRuns = true });

        var read = await HostPipelineRunsStart.Read(_provider.Object, EtlHost, NullLogger<HostPipelineRunsStartTests>.Instance, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        var expected = HostPipelineRunsLog<HostPipelineRunsStartTests>.OperationalConnectionNotStated(NullLogger<HostPipelineRunsStartTests>.Instance, EtlHost).Code;
        read.Messages.ShouldContain(message => message.Code == expected);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task ARowWithNoImplementationRecordStopsTheHostWithItsCode()
    {
        _provider.Setup(p => p.Get(EtlHost, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPipelineRunsImplementationConfiguration>.NoValue());
        _provider.Setup(p => p.HasRow(EtlHost, It.IsAny<CancellationToken>())).ReturnsAsync(Result<bool>.Succeeded(true));

        var read = await HostPipelineRunsStart.Read(_provider.Object, EtlHost, NullLogger<HostPipelineRunsStartTests>.Instance, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        var expected = HostPipelineRunsLog<HostPipelineRunsStartTests>.ImplementationRowMissing(NullLogger<HostPipelineRunsStartTests>.Instance, EtlHost).Code;
        read.Messages.ShouldContain(message => message.Code == expected);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(true, null)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task ARowThatLeavesARunSwitchUnstatedStopsTheHostWithItsCode(bool? hostsRuns, bool? hostsQueuedRuns)
    {
        RowIs(new HostPipelineRunsConfiguration { Name = EtlHost, OperationalConnection = "OpsDb", HostsRuns = hostsRuns, HostsQueuedRuns = hostsQueuedRuns });

        var read = await HostPipelineRunsStart.Read(_provider.Object, EtlHost, NullLogger<HostPipelineRunsStartTests>.Instance, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        var expected = HostPipelineRunsLog<HostPipelineRunsStartTests>.RunSwitchesNotStated(NullLogger<HostPipelineRunsStartTests>.Instance, EtlHost).Code;
        read.Messages.ShouldContain(message => message.Code == expected);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public async Task AReadThatFailsStopsTheHostWithTheReadsOwnMessage()
    {
        var failed = new GenericMessage(MessageSeverity.Error, "the server tier could not be read");
        _provider.Setup(p => p.Get(EtlHost, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(failed));

        var read = await HostPipelineRunsStart.Read(_provider.Object, EtlHost, NullLogger<HostPipelineRunsStartTests>.Instance, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Messages.ShouldContain(failed);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Configuration")]
    public void TheRowReadWhileTheHostRegistersIsTheOneNamedForTheHost()
    {
        RowIs(new HostPipelineRunsConfiguration { Name = EtlHost, OperationalConnection = "OpsDb", HostsRuns = true, HostsQueuedRuns = false });
        var builder = Builder();
        builder.Services.AddSingleton(new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object);
        builder.Services.AddSingleton<IAuthenticationContextAccessor, AuthenticationContextAccessor>();
        builder.Services.AddSingleton(_provider.Object);

        var read = HostPipelineRunsStart.ReadAtRegistration(builder, NullLoggerFactory.Instance);

        read.IsSuccess.ShouldBeTrue();
        read.ShouldHaveSucceeded().ShouldNotBeNull().HostsQueuedRuns.ShouldBeFalse();
        _provider.Verify(p => p.Get(EtlHost, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Configuration")]
    public void AHostWithNoConfigurationGatewayCannotReadItsRowAndDoesNotStart()
    {
        var builder = Builder();
        builder.Services.AddSingleton<IAuthenticationContextAccessor, AuthenticationContextAccessor>();
        builder.Services.AddSingleton(_provider.Object);

        var read = HostPipelineRunsStart.ReadAtRegistration(builder, NullLoggerFactory.Instance);

        read.IsFailure.ShouldBeTrue();
        var expected = HostPipelineRunsLog<HostPipelineRunsStartTests>.ReadServiceMissing(NullLogger<HostPipelineRunsStartTests>.Instance, nameof(IConfigurationGatewayProvider)).Code;
        read.Messages.ShouldContain(message => message.Code == expected);
    }

    // The host being registered: its services so far, and its environment, whose application name is the name of its row.
    private static IHostApplicationBuilder Builder()
    {
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(e => e.ApplicationName).Returns(EtlHost);
        var builder = new Mock<IHostApplicationBuilder>();
        builder.SetupGet(b => b.Services).Returns(new ServiceCollection());
        builder.SetupGet(b => b.Environment).Returns(environment.Object);
        return builder.Object;
    }

    private void RowIs(HostPipelineRunsConfiguration row)
        => _provider.Setup(p => p.Get(row.Name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPipelineRunsImplementationConfiguration>.Succeeded(row));
}
