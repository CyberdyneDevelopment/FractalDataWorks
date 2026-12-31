using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests.DataQuery;

/// <summary>
/// FDW-5446: on a host with workspaces, the owner of a Scoped variation is a caller who may change the workspace that owns it; a reader or an outsider holds the
/// variation without owning it; a decision that cannot be made is a failure; a data view stays with the user who owns it.
/// </summary>
public sealed class VariationChainAccessWorkspaceTests
{
    private static readonly Guid WorkspaceId = Guid.NewGuid();
    private static readonly Guid Owner = Guid.NewGuid();

    private static VariationDataSetConfiguration Scoped() => new()
    {
        Id = Guid.NewGuid(), Name = "west", VariationName = "west", Implementation = VariationDataSetConfiguration.ImplementationName,
        OwnerWorkspaceId = WorkspaceId, BaseDataSetId = Guid.NewGuid(),
    };

    private static IWorkspaceConfigurationProvider Holding(IWorkspaceImplementationConfiguration? workspace, out Mock<IWorkspaceConfigurationProvider> provider)
    {
        provider = new Mock<IWorkspaceConfigurationProvider>();
        provider.Setup(p => p.Get(WorkspaceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((workspace is null ? Result<IWorkspaceImplementationConfiguration>.NoValue() : Result<IWorkspaceImplementationConfiguration>.Succeeded(workspace)));
        return provider.Object;
    }

    private static IWorkspaceAccessPolicy MayManage(Result answer)
    {
        var policy = new Mock<IWorkspaceAccessPolicy>();
        policy.Setup(p => p.MayManageItems(It.IsAny<IWorkspaceImplementationConfiguration>(), "DataSet", It.IsAny<CancellationToken>())).ReturnsAsync(answer);
        return policy.Object;
    }

    private static VariationChainAccess Access(IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy policy, string? userId = null)
    {
        var accessor = new AuthenticationContextAccessor { Current = null };
        if (userId is not null)
        {
            var caller = new Mock<IAuthenticationContext>();
            caller.Setup(c => c.UserId).Returns(userId);
            accessor.Current = caller.Object;
        }

        return new VariationChainAccess(workspaces, policy, accessor);
    }

    private static WorkspaceConfiguration Workspace() => new WorkspaceConfiguration { Id = WorkspaceId, Name = "West team" };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW5446")]
    public async Task ACallerWhoMayChangeTheOwningWorkspaceOwnsAScopedVariationsChain()
    {
        var answer = await Access(Holding(Workspace(), out _), MayManage(Result.Succeeded())).MayShowChain(Scoped(), TestContext.Current.CancellationToken);

        answer.HasSucceeded(out var answerValue).ShouldBeTrue(answer.CurrentMessage);
        answerValue.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW5446")]
    public async Task AReaderOrAnOutsiderHoldsTheVariationWithoutOwningIt()
    {
        var refused = Failure.From(WorkspacesResultCodes.ByName("WorkspaceNotVisible"), NullLogger.Instance);

        var answer = await Access(Holding(Workspace(), out _), MayManage(refused)).MayShowChain(Scoped(), TestContext.Current.CancellationToken);

        answer.HasSucceeded(out var answerValue).ShouldBeTrue(answer.CurrentMessage);
        answerValue.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW5446")]
    public async Task AnAccessDecisionThatCouldNotBeMadeIsAFailureAndNotANo()
    {
        var undecided = Failure.From(WorkspacesResultCodes.ByName("WorkspaceAccessUndetermined"), NullLogger.Instance);

        var answer = await Access(Holding(Workspace(), out _), MayManage(undecided)).MayShowChain(Scoped(), TestContext.Current.CancellationToken);

        answer.IsFailure.ShouldBeTrue();
    }

    // FDW-6830: a cancelled access decision is neither a refusal (no) nor a decision that could not be made; it passes up whole.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW6830")]
    public async Task AnAccessDecisionThatWasCancelledPassesUpAsCancelled()
    {
        var cancelled = Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult();

        var answer = await Access(Holding(Workspace(), out _), MayManage(cancelled)).MayShowChain(Scoped(), TestContext.Current.CancellationToken);

        answer.IsFailure.ShouldBeFalse();
        answer.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW5446")]
    public async Task AWorkspaceThatCannotBeFoundHasNoOneActingInItAndTheAccessPolicyIsNotAsked()
    {
        var policy = new Mock<IWorkspaceAccessPolicy>(MockBehavior.Strict);

        var answer = await Access(Holding(null, out _), policy.Object).MayShowChain(Scoped(), TestContext.Current.CancellationToken);

        answer.HasSucceeded(out var answerValue).ShouldBeTrue(answer.CurrentMessage);
        answerValue.ShouldBeFalse();
        policy.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW5446")]
    public async Task ADataViewStaysWithTheUserWhoOwnsItAndNoWorkspaceIsAsked()
    {
        var view = Scoped();
        view.OwnerWorkspaceId = null;
        view.OwnerUserId = Owner;
        var workspaces = new Mock<IWorkspaceConfigurationProvider>(MockBehavior.Strict);
        var policy = new Mock<IWorkspaceAccessPolicy>(MockBehavior.Strict);

        var mine = await Access(workspaces.Object, policy.Object, Owner.ToString()).MayShowChain(view, TestContext.Current.CancellationToken);
        var other = await Access(workspaces.Object, policy.Object, Guid.NewGuid().ToString()).MayShowChain(view, TestContext.Current.CancellationToken);

        mine.ShouldHaveSucceeded().ShouldBeTrue();
        other.ShouldHaveSucceeded().ShouldBeFalse();
        workspaces.VerifyNoOtherCalls();
        policy.VerifyNoOtherCalls();
    }
}
