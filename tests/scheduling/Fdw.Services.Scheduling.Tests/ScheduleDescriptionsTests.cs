using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Scheduling.Tests;

/// <summary>
/// A schedule's description lives in the descriptions table and not on <c>sched.ScheduleConfiguration</c> (FDW-6208): the provider describes the schedule in the unit
/// of its save and removes it with the schedule; the domain provider's base reads the text with the schedule's row (FDW-8147). The writer and the query parts are
/// strict stand-ins; <c>DescriptionServiceTests</c> covers what they do.
/// </summary>
[Trait("Category", "Descriptions")]
public sealed class ScheduleDescriptionsTests
{
    private static readonly Guid Nightly = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Hourly = Guid.Parse("00000000-0000-0000-0000-0000000000a2");

    private readonly Mock<IDescriptionWriter> _writer = new(MockBehavior.Strict);
    private readonly Mock<IDescriptionQueries> _queries = new(MockBehavior.Strict);

    private ScheduleConfigurationProvider Schedules()
        => new(
            NullLogger<ScheduleConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>(MockBehavior.Strict).Object, "PlatformConfiguration", "sched", "Schedule",
            _writer.Object, _queries.Object);

    [Fact]
    [Trait("Priority", "P0")]
    public void TheProviderDeclaresTheWriteAndOwnTextAndTheRemovalSoEveryPathOfTheBaseCallsThem()
    {
        var schedules = Schedules();

        schedules.ShouldBeAssignableTo<IConfigurationWriteObserver<IScheduleImplementationConfiguration>>();
        schedules.ShouldBeAssignableTo<IConfigurationOwnText<IScheduleImplementationConfiguration>>();
        schedules.ShouldNotBeAssignableTo<IConfigurationReadObserver<IScheduleImplementationConfiguration>>();
        schedules.ShouldBeAssignableTo<IReferencedConfigurationProvider<IScheduleImplementationConfiguration>>();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void TheProviderReadsItsOwnTextWithItsRowAndItsListSearchesTheNameAndThatText()
    {
        var provider = Schedules();
        var record = new ScheduleImplementationConfiguration { Id = Guid.NewGuid(), Name = "described" };

        provider.SetOwnText(record, "The text the row read");

        record.Description.ShouldBe("The text the row read");
        provider.DescriptionType.ShouldBe("Schedule");
        provider.SearchedFields.ShouldBe(["Name"]);
        provider.ContainedDescriptionTypes.ShouldBeEmpty();
        provider.Descriptions.ShouldBeSameAs(_queries.Object);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void TheRecordsMapperHasNoDescriptionSoNoReadSelectsTheColumnAndNoSaveWritesIt()
    {
        new ScheduleImplementationConfigurationPocoMapper().GetPropertyNames().ShouldNotContain("Description");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("Runs the nightly load of the order data sets.")]
    [InlineData(null)]
    [InlineData("")]
    public async Task ASavedScheduleIsDescribedUnderTheScheduleTypeWithTheTextItCarriesOrNone(string? text)
    {
        _writer
            .Setup(w => w.Describe("Schedule", "Text", Nightly, "nightly", text, It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());

        var written = await Schedules().Written(
            new ScheduleImplementationConfiguration { Id = Nightly, Name = "nightly", Description = text }, null!, TestContext.Current.CancellationToken);

        written.IsSuccess.ShouldBeTrue();
        _writer.VerifyAll();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFailedDescriptionFailsTheSaveSoItsUnitRollsBack()
    {
        _writer
            .Setup(w => w.Describe("Schedule", "Text", Nightly, "nightly", "Nightly", It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Failure(new Fdw.Messages.GenericMessage("language not stated")));

        var written = await Schedules().Written(
            new ScheduleImplementationConfiguration { Id = Nightly, Name = "nightly", Description = "Nightly" }, null!, TestContext.Current.CancellationToken);

        written.IsFailure.ShouldBeTrue();
        written.CurrentMessage.ShouldNotBeNull().ShouldContain("language not stated");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task EachWritePassesTheCallersToken()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        _writer.Setup(w => w.Describe("Schedule", "Text", Nightly, "nightly", "Nightly", It.IsAny<ConfigurationWriteScope>(), cancelled.Token)).ReturnsAsync(GenericResult.Success());
        _writer.Setup(w => w.DeleteAbout("Schedule", Nightly, It.IsAny<ConfigurationWriteScope>(), cancelled.Token)).ReturnsAsync(GenericResult.Success());

        await Schedules().Written(new ScheduleImplementationConfiguration { Id = Nightly, Name = "nightly", Description = "Nightly" }, null!, cancelled.Token);
        await Schedules().RemoveReferences(Nightly, null!, cancelled.Token);

        _writer.VerifyAll();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task DeletingAScheduleRemovesItsDescriptionsInEveryLanguage()
    {
        _writer.Setup(w => w.DeleteAbout("Schedule", Nightly, It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());

        (await Schedules().RemoveReferences(Nightly, null!, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        _writer.VerifyAll();
    }
}
