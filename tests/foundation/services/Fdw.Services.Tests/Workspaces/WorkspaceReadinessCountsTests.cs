using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Endpoints;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>FDW-8984: the readiness report counts a workspace's open questions through the count collection, one class per count.</summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class WorkspaceReadinessCountsTests
{
    private static WorkspaceConfiguration Workspace() => new() { Id = Guid.NewGuid(), Name = "Sketch" };

    private static ServiceProvider Services(IGenericResult<IReadOnlyList<WorkspaceOpenQuestion>> answer)
    {
        var questions = new Mock<IWorkspaceOpenQuestions>(MockBehavior.Strict);
        questions.Setup(q => q.RaisedIn(It.IsAny<Guid>(), It.IsAny<System.Threading.CancellationToken>())).ReturnsAsync(answer);
        return new ServiceCollection().AddSingleton(questions.Object).BuildServiceProvider();
    }

    private static WorkspaceOpenQuestion Question(string body) => new(Guid.NewGuid(), "DataSet", Guid.NewGuid(), body, Guid.NewGuid());

    [Fact]
    public async Task TheOpenQuestionsCountIsTheNumberOfQuestionsTheReaderGives()
    {
        using var services = Services(GenericResult<IReadOnlyList<WorkspaceOpenQuestion>>.Success([Question("One?"), Question("Two?")]));
        var report = new WorkspaceReadinessResponse();

        var counted = await WorkspaceReadinessCounts.ByName("OpenQuestions")
            .Count(Workspace(), report, services, NullLogger.Instance, TestContext.Current.CancellationToken);

        counted.IsSuccess.ShouldBeTrue(counted.CurrentMessage);
        report.OpenQuestions.ShouldBe(2);
    }

    [Fact]
    public async Task AWorkspaceWithNoOpenQuestionsCountsZero()
    {
        using var services = Services(GenericResult<IReadOnlyList<WorkspaceOpenQuestion>>.Success([]));
        var report = new WorkspaceReadinessResponse();

        var counted = await WorkspaceReadinessCounts.ByName("OpenQuestions")
            .Count(Workspace(), report, services, NullLogger.Instance, TestContext.Current.CancellationToken);

        counted.IsSuccess.ShouldBeTrue(counted.CurrentMessage);
        report.OpenQuestions.ShouldBe(0);
    }

    [Fact]
    public async Task AReadThatFailsEndsTheCountAsItWasAndLeavesTheReportAlone()
    {
        var failed = GenericResult<IReadOnlyList<WorkspaceOpenQuestion>>.Failure(
            WorkspacesResultCodes.ByName("WorkspaceAccessUndetermined"), NullLogger.Instance, ResultDetails.Create("name", "Sketch"));
        using var services = Services(failed);
        var report = new WorkspaceReadinessResponse();

        var counted = await WorkspaceReadinessCounts.ByName("OpenQuestions")
            .Count(Workspace(), report, services, NullLogger.Instance, TestContext.Current.CancellationToken);

        counted.IsFailure.ShouldBeTrue();
        counted.Code!.Name.ShouldBe("WorkspaceAccessUndetermined");
        report.OpenQuestions.ShouldBe(0);
    }

    private static ServiceProvider DocumentServices(IGenericResult mayRead, IGenericResult<int> count)
    {
        var access = new Mock<IWorkspaceAccessPolicy>(MockBehavior.Strict);
        access.Setup(a => a.MayReadItems(It.IsAny<IWorkspaceImplementationConfiguration>(), DocumentItemType.KindName, It.IsAny<System.Threading.CancellationToken>())).ReturnsAsync(mayRead);
        var documents = new Mock<IWorkspaceDocuments>(MockBehavior.Strict);
        documents.Setup(d => d.Count(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<System.Threading.CancellationToken>())).ReturnsAsync(count);
        return new ServiceCollection().AddSingleton(access.Object).AddSingleton(documents.Object).BuildServiceProvider();
    }

    [Fact]
    public async Task TheDocumentsCountIsTheNumberTheDocumentServiceGivesToACallerWhoMayRead()
    {
        using var services = DocumentServices(GenericResult.Success(), GenericResult<int>.Success(3));
        var report = new WorkspaceReadinessResponse();

        var counted = await WorkspaceReadinessCounts.ByName("Documents")
            .Count(Workspace(), report, services, NullLogger.Instance, TestContext.Current.CancellationToken);

        counted.IsSuccess.ShouldBeTrue(counted.CurrentMessage);
        report.Documents.ShouldBe(3);
    }

    [Fact]
    public async Task ACallerWhoMayViewAndMayNotReadGetsNoCountAndTheDocumentServiceIsNotAsked()
    {
        var denied = GenericResult.Failure(
            WorkspacesResultCodes.ByName("WorkspaceReadNotPermitted"), NullLogger.Instance, ResultDetails.Create("name", "Sketch"));
        var access = new Mock<IWorkspaceAccessPolicy>(MockBehavior.Strict);
        access.Setup(a => a.MayReadItems(It.IsAny<IWorkspaceImplementationConfiguration>(), DocumentItemType.KindName, It.IsAny<System.Threading.CancellationToken>())).ReturnsAsync(denied);
        using var services = new ServiceCollection().AddSingleton(access.Object).BuildServiceProvider();
        var report = new WorkspaceReadinessResponse();

        var counted = await WorkspaceReadinessCounts.ByName("Documents")
            .Count(Workspace(), report, services, NullLogger.Instance, TestContext.Current.CancellationToken);

        counted.IsSuccess.ShouldBeTrue(counted.CurrentMessage);
        report.Documents.ShouldBeNull();
    }

    [Fact]
    public async Task ADecisionThatCannotBeMadeEndsTheDocumentsCountAsItWasGiven()
    {
        var undetermined = GenericResult.Failure(
            WorkspacesResultCodes.ByName("WorkspaceAccessUndetermined"), NullLogger.Instance, ResultDetails.Create("name", "Sketch"));
        using var services = DocumentServices(undetermined, GenericResult<int>.Success(3));
        var report = new WorkspaceReadinessResponse();

        var counted = await WorkspaceReadinessCounts.ByName("Documents")
            .Count(Workspace(), report, services, NullLogger.Instance, TestContext.Current.CancellationToken);

        counted.IsFailure.ShouldBeTrue();
        counted.Code!.Name.ShouldBe("WorkspaceAccessUndetermined");
        report.Documents.ShouldBeNull();
    }

    [Fact]
    public async Task ACountNoOptionHoldsIsRefusedAsTheReportsOwnFaultNotCountedAsNothing()
    {
        using var services = Services(GenericResult<IReadOnlyList<WorkspaceOpenQuestion>>.Success([]));

        var counted = await WorkspaceReadinessCounts.ByName("Attachments")
            .Count(Workspace(), new WorkspaceReadinessResponse(), services, NullLogger.Instance, TestContext.Current.CancellationToken);

        counted.IsFailure.ShouldBeTrue();
        counted.Code!.Name.ShouldBe("WorkspaceReadinessCountUnknown");
    }
}
