using System.Threading;
using Fdw.Results;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Scheduling.Tests;

/// <summary>
/// A schedule's fires go over the connection the schedule names; a schedule that names none sends them over the scheduler host's
/// PipelineJobDispatch connection.
/// </summary>
public sealed class ScheduleDispatchTargetTests
{
    private static (ScheduleDispatchTarget Target, Mock<IPipelineJobClientProvider> Clients, IPipelineJobClient Named, IPipelineJobClient Default) Target()
    {
        var named = new Mock<IPipelineJobClient>().Object;
        var byDefault = new Mock<IPipelineJobClient>().Object;
        var clients = new Mock<IPipelineJobClientProvider>();
        clients.Setup(provider => provider.Get("ApiJobs", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPipelineJobClient>.Succeeded(named));
        clients.Setup(provider => provider.GetDefault(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPipelineJobClient>.Succeeded(byDefault));
        return (new ScheduleDispatchTarget(clients.Object), clients, named, byDefault);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public async Task AScheduleThatNamesAConnectionSendsItsFiresOverIt()
    {
        var (target, clients, named, _) = Target();
        var schedule = new ScheduleImplementationConfiguration { Name = "Prompts", DispatchConnectionName = "ApiJobs" };

        var client = await target.Get(schedule, TestContext.Current.CancellationToken);

        client.IsSuccess.ShouldBeTrue();
        client.ShouldHaveSucceeded().ShouldBeSameAs(named);
        clients.Verify(provider => provider.GetDefault(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public async Task AScheduleThatNamesNoConnectionSendsItsFiresOverTheHostDefault()
    {
        var (target, clients, _, byDefault) = Target();
        var schedule = new ScheduleImplementationConfiguration { Name = "Nightly" };

        var client = await target.Get(schedule, TestContext.Current.CancellationToken);

        client.IsSuccess.ShouldBeTrue();
        client.ShouldHaveSucceeded().ShouldBeSameAs(byDefault);
        clients.Verify(provider => provider.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("")]
    [InlineData("a-connection-name-of-201-characters")]
    [Trait("Priority", "P1")]
    [Trait("Category", "Scheduling")]
    public async Task ABlankOrOverLongConnectionNameIsRefusedAndSendsNowhere(string stated)
    {
        var (target, clients, _, _) = Target();
        var name = stated.AsSpan().StartsWith('a') ? new string('a', 201) : stated;
        var schedule = new ScheduleImplementationConfiguration { Name = "Nightly", DispatchConnectionName = name };

        var client = await target.Get(schedule, TestContext.Current.CancellationToken);

        client.IsFailure.ShouldBeTrue();
        client.Messages.ShouldContain(message => message.Code == ScheduleDispatchLog<ScheduleDispatchTargetTests>.ConnectionNameNotUsable(NullLogger<ScheduleDispatchTargetTests>.Instance, "Nightly", 200).Code);
        clients.Verify(provider => provider.GetDefault(It.IsAny<CancellationToken>()), Times.Never);
        clients.Verify(provider => provider.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Scheduling")]
    public async Task AConnectionTheScheduleNamesThatCannotBeUsedIsTheFireFailure()
    {
        var clients = new Mock<IPipelineJobClientProvider>();
        clients.Setup(provider => provider.Get("Gone", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("The platform has no connection named 'Gone'")));
        var schedule = new ScheduleImplementationConfiguration { Name = "Prompts", DispatchConnectionName = "Gone" };

        var client = await new ScheduleDispatchTarget(clients.Object).Get(schedule, TestContext.Current.CancellationToken);

        client.IsFailure.ShouldBeTrue();
        client.CurrentMessage.ShouldNotBeNull().ShouldContain("Gone");
        clients.Verify(provider => provider.GetDefault(It.IsAny<CancellationToken>()), Times.Never);
    }
}
