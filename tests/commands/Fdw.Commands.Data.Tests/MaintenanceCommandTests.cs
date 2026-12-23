using System;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;

namespace Fdw.Commands.Data.Tests;

/// <summary>A maintenance command is judged before any store is reached (FDW-10372).</summary>
public sealed class MaintenanceCommandTests
{
    private static readonly MaintainedObject Orders = new("sales", "Orders");
    private static readonly DateTimeOffset Moment = new(2026, 7, 1, 12, 0, 0, TimeSpan.Zero);

    private static RebuildIndexesCommand Rebuild(decimal reorganize = 10, decimal rebuild = 30, int minimumPages = 1000) =>
        new(false, [Orders], reorganize, rebuild, minimumPages, null);

    private static PurgeRowsCommand Purge(string dateColumn = "LoggedAt", string? zone = null, int mostRows = 500) =>
        new(Orders, dateColumn, Moment, zone, mostRows, null);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public void TheFamilyHoldsItsCommandsUnderTheirCategory()
    {
        Rebuild().CommandType.ShouldBe("RebuildIndexes");
        new UpdateStatisticsCommand(true, [], null).CommandType.ShouldBe("UpdateStatistics");
        new BackUpLogCommand("/backup/log.trn", null).CommandType.ShouldBe("BackUpLog");
        new CycleErrorLogCommand(null, null).CommandType.ShouldBe("CycleErrorLog");
        Purge().CommandType.ShouldBe("PurgeRows");
        Purge().Category.ShouldBe("Maintenance");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void SoundCommandsHaveNoProblem()
    {
        Rebuild().FirstProblem().ShouldBeNull();
        new UpdateStatisticsCommand(true, [], new MaintenanceTimeout(TimeSpan.FromMinutes(5), "step 'Nightly'")).FirstProblem().ShouldBeNull();
        new BackUpLogCommand("/backup/log.trn", null).FirstProblem().ShouldBeNull();
        new CycleErrorLogCommand(null, null).FirstProblem().ShouldBeNull();
        new CycleErrorLogCommand(new MaintainedObject("dbo", "CycleLog"), null).FirstProblem().ShouldBeNull();
        Purge().FirstProblem().ShouldBeNull();
        Purge(zone: "America/Chicago").FirstProblem().ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void AnEmptyListOfTablesIsNotReadAsEveryTable()
    {
        new UpdateStatisticsCommand(false, [], null).FirstProblem().ShouldNotBeNull().Message.ShouldContain("lists no table");
        new UpdateStatisticsCommand(true, [Orders], null).FirstProblem().ShouldNotBeNull().Message.ShouldContain("also lists tables");
        new UpdateStatisticsCommand(false, [Orders, Orders], null).FirstProblem().ShouldNotBeNull().Message.ShouldContain("listed twice");
        new UpdateStatisticsCommand(false, [new MaintainedObject("", "Orders")], null).FirstProblem().ShouldNotBeNull().Message.ShouldContain("no path");
    }

    [Theory]
    [InlineData(-1, 30, 0)]
    [InlineData(10, 101, 0)]
    [InlineData(40, 30, 0)]
    [InlineData(10, 30, -1)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ThresholdsThatCannotHoldAreRefused(int reorganize, int rebuild, int minimumPages)
    {
        Rebuild(reorganize, rebuild, minimumPages).FirstProblem().ShouldNotBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void APurgeWithoutAColumnALimitOrARealTimeZoneIsRefused()
    {
        Purge(dateColumn: " ").FirstProblem().ShouldNotBeNull().Message.ShouldContain("no date column");
        Purge(mostRows: 0).FirstProblem().ShouldNotBeNull().Message.ShouldContain("not at least one");
        Purge(zone: "Mars/Olympus").FirstProblem().ShouldNotBeNull().Message.ShouldContain("not a time zone");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void APurgeComparesInTheFormOfTheColumnsDates()
    {
        Purge(zone: "America/Chicago").BeforeAsColumnDate().ShouldBeOfType<DateTime>().ShouldBe(new DateTime(2026, 7, 1, 7, 0, 0));
        new PurgeRowsCommand(Orders, "LoggedAt", new DateTimeOffset(2026, 7, 1, 7, 0, 0, TimeSpan.FromHours(-5)), null, 1, null)
            .BeforeAsColumnDate().ShouldBeOfType<DateTimeOffset>().Offset.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public void ATimeoutHasALengthAndAnOwner()
    {
        new BackUpLogCommand("/backup/log.trn", new MaintenanceTimeout(TimeSpan.Zero, "step 'Nightly'")).FirstProblem().ShouldNotBeNull().Message.ShouldContain("longer than zero");
        new BackUpLogCommand("/backup/log.trn", new MaintenanceTimeout(TimeSpan.FromSeconds(1), " ")).FirstProblem().ShouldNotBeNull().Message.ShouldContain("who set it");
        new BackUpLogCommand(" ", null).FirstProblem().ShouldNotBeNull().Message.ShouldContain("no destination");
    }
}
