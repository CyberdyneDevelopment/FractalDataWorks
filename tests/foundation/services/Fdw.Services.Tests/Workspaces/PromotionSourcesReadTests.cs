using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Promotions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>FDW-8984 review: the promotion reader's answer never depends on the order a read gave the records in, and a failed user read ends the read.</summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class PromotionSourcesReadTests
{
    private static readonly DateTimeOffset Moment = DateTimeOffset.Parse("2026-12-02T09:00:00+00:00", System.Globalization.CultureInfo.InvariantCulture);
    private static readonly Guid Thing = Guid.NewGuid();
    private static readonly Guid Person = Guid.NewGuid();

    private static WorkspacePromotionRecord Record(Guid id, Guid from, Guid to) =>
        new(id, "promotion", from, to, "DataSet", Thing, Person, Moment);

    private static PromotionSources Sources(
        IReadOnlyList<WorkspacePromotionRecord> records, IReadOnlyList<DataWorkspaceConfiguration> workspaces, IGenericResult<IUserImplementationConfiguration> user)
    {
        var recordReads = new Mock<IWorkspacePromotionRecords>(MockBehavior.Strict);
        recordReads.Setup(r => r.Of(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<WorkspacePromotionRecord>>.Success(records));

        var workspaceReads = new Mock<IWorkspaceConfigurationProvider>(MockBehavior.Strict);
        workspaceReads.Setup(p => p.GetSet(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> ids, int _, ConfigurationReadOptions _, CancellationToken _) =>
                GenericResult<IReadOnlyList<IWorkspaceImplementationConfiguration>>.Success([.. workspaces.Where(w => ids.Contains(w.Id))]));

        var access = new Mock<IWorkspaceAccessPolicy>(MockBehavior.Strict);
        access.Setup(a => a.MayView(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());

        var users = new Mock<IUserConfigurationProvider>(MockBehavior.Strict);
        users.Setup(u => u.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(user);

        return new PromotionSources(recordReads.Object, workspaceReads.Object, access.Object, users.Object, NullLogger<PromotionSources>.Instance);
    }

    private static IGenericResult<IUserImplementationConfiguration> Named(string name)
    {
        var user = new Mock<IUserImplementationConfiguration>();
        user.SetupGet(x => x.Name).Returns(name);
        return GenericResult<IUserImplementationConfiguration>.Success(user.Object);
    }

    [Fact]
    public async Task TwoRecordsOfOneInstantAnswerTheSameWhicheverOrderTheReadGivesThem()
    {
        var older = new DataWorkspaceConfiguration { Id = Guid.NewGuid(), Name = "Older" };
        var newer = new DataWorkspaceConfiguration { Id = Guid.NewGuid(), Name = "Newer" };
        var small = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var large = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var smaller = Record(small, older.Id, Guid.NewGuid());
        var larger = Record(large, newer.Id, Guid.NewGuid());

        var forward = await Sources([smaller, larger], [older, newer], Named("Ada")).PromotedFrom("DataSet", Thing, TestContext.Current.CancellationToken);
        var reversed = await Sources([larger, smaller], [older, newer], Named("Ada")).PromotedFrom("DataSet", Thing, TestContext.Current.CancellationToken);

        forward.IsSuccess.ShouldBeTrue(forward.CurrentMessage);
        reversed.IsSuccess.ShouldBeTrue(reversed.CurrentMessage);
        forward.Value!.WorkspaceName.ShouldBe("Newer", "the greater Id is the newer of two records of one instant");
        reversed.Value!.WorkspaceName.ShouldBe(forward.Value.WorkspaceName);
    }

    [Fact]
    public async Task AUserReadThatFailsEndsTheReadAsItWasGivenAndIsNotADepartedAccount()
    {
        var source = new DataWorkspaceConfiguration { Id = Guid.NewGuid(), Name = "Sketch" };
        var failed = GenericResult<IUserImplementationConfiguration>.Failure(
            WorkspacesResultCodes.ByName("WorkspaceAccessUndetermined"), NullLogger.Instance, ResultDetails.Create("name", "users"));

        var read = await Sources([Record(Guid.NewGuid(), source.Id, Guid.NewGuid())], [source], failed)
            .PromotedFrom("DataSet", Thing, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue("an unreadable user store must not look like a departed account");
        read.Code!.Name.ShouldBe("WorkspaceAccessUndetermined");
    }

    [Fact]
    public async Task AHiddenSourceIsAnsweredAsPromotedAndNothingMoreWithoutLookingAnybodyUp()
    {
        var failed = GenericResult<IUserImplementationConfiguration>.Failure(
            WorkspacesResultCodes.ByName("WorkspaceAccessUndetermined"), NullLogger.Instance, ResultDetails.Create("name", "users"));

        // The source is not among the workspaces the caller may read, so it is hidden; a user read would fail the answer, and none is made.
        var read = await Sources([Record(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid())], [], failed)
            .PromotedFrom("DataSet", Thing, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldBe(WorkspacePromotedFrom.Hidden);
    }

    [Fact]
    public async Task ABlankUserNameAnswersNullNeverEmpty()
    {
        var source = new DataWorkspaceConfiguration { Id = Guid.NewGuid(), Name = "Sketch" };

        var read = await Sources([Record(Guid.NewGuid(), source.Id, Guid.NewGuid())], [source], Named(string.Empty))
            .PromotedFrom("DataSet", Thing, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value!.PromotedByName.ShouldBeNull();
        read.Value.WorkspaceName.ShouldBe("Sketch");
    }
}
