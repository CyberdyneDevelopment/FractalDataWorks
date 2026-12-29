using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.DataOwners;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>FDW-11065: an update that gives a data set to a workspace requires the right to attach it there, for a data set of any kind.</summary>
public sealed class DataSetOwnerAttachRightTests
{
    private static readonly Guid Present = Guid.NewGuid();
    private static readonly Guid Target = Guid.NewGuid();

    private readonly Mock<IWorkspaceConfigurationProvider> _workspaces = new(MockBehavior.Strict);
    private readonly Mock<IWorkspaceAccessPolicy> _access = new(MockBehavior.Strict);

    private static IDataSetImplementationConfiguration Stored(string kind)
    {
        IDataSetImplementationConfiguration dataSet = string.Equals(kind, "Graph", StringComparison.Ordinal)
            ? new GraphDataSetConfiguration { Id = Guid.NewGuid(), Name = "Sales", Implementation = GraphDataSetConfiguration.ImplementationName }
            : new SimpleDataSetConfiguration { Id = Guid.NewGuid(), Name = "Sales", Implementation = SimpleDataSetConfiguration.ImplementationName };
        DataSetOwners.Set((IOwnedDataSetConfiguration)dataSet, new DataSetOwner("Workspace", Present));
        return dataSet;
    }

    // A caller who may add to the target workspace; what MayAttachDataSet answers is what differs from one test to the next.
    private void Workspaces(Guid dataSetId, IGenericResult attaches)
    {
        foreach (var id in new[] { Present, Target })
        {
            _workspaces.Setup(w => w.Get(id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(GenericResult<IWorkspaceImplementationConfiguration>.Success(new WorkspaceConfiguration { Id = id, Name = "Scouting" }));
        }

        _access.Setup(a => a.MayManageItems(It.IsAny<IWorkspaceImplementationConfiguration>(), "DataSet", It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        _access.Setup(a => a.MayView(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        _access.Setup(a => a.MayAddItems(It.IsAny<IWorkspaceImplementationConfiguration>(), "DataSet", It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        _access.Setup(a => a.MayAttachDataSet(It.Is<IWorkspaceImplementationConfiguration>(w => w.Id == Target), dataSetId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attaches);
    }

    private Task<IGenericResult> Update(IDataSetImplementationConfiguration stored, Guid owner)
    {
        var context = new Mock<IAuthenticationContext>(MockBehavior.Strict);
        context.SetupGet(c => c.UserId).Returns(Guid.NewGuid().ToString("D"));
        var authentication = new Mock<IAuthenticationContextAccessor>(MockBehavior.Strict);
        authentication.SetupGet(a => a.Current).Returns(context.Object);
        var service = new DataSetOwnerService(
            NullLogger<DataSetOwnerService>.Instance, _workspaces.Object, _access.Object, Mock.Of<IUserNames>(MockBehavior.Strict), authentication.Object);
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton<IDataSetOwnerChecks>(service).AddSingleton(service).BuildServiceProvider(),
        };

        return DataSetOwnerRequests.ApplyToUpdate(
            new DataSetOwnerPayload { Kind = "Workspace", Id = owner }, stored, http, NullLogger.Instance, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Simple")]
    [InlineData("Graph")]
    public async Task ACallerWithoutTheGrantCannotGiveTheDataSetToAnotherWorkspace(string kind)
    {
        var stored = Stored(kind);
        Workspaces(stored.Id, GenericResult.Failure(WorkspacesResultCodes.ByName("DataSetGrantNotPermitted"), NullLogger.Instance));

        var result = await Update(stored, Target);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => message.Code == "Workspaces-100004");
        stored.OwnerOrNone().ShouldBe(new DataSetOwner("Workspace", Present));
    }

    [Theory]
    [InlineData("Simple")]
    [InlineData("Graph")]
    public async Task AManagerWhoMayAttachToTheNewWorkspaceGivesTheDataSetToIt(string kind)
    {
        var stored = Stored(kind);
        Workspaces(stored.Id, GenericResult.Success());

        var result = await Update(stored, Target);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        stored.OwnerOrNone().ShouldBe(new DataSetOwner("Workspace", Target));
    }

    [Theory]
    [InlineData("Simple")]
    [InlineData("Graph")]
    public async Task AnUpdateThatStatesThePresentOwnerIsNotJudged(string kind)
    {
        var result = await Update(Stored(kind), Present);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _workspaces.VerifyNoOtherCalls();
        _access.VerifyNoOtherCalls();
    }
}
