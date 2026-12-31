using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Workspaces;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// FDW-6830: a workspace read hides a refusal (as an absent workspace) and leaves out a data set that fails to read; a cancel is
/// neither, and each read passes it up whole.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class WorkspaceReadCancelTests
{
    private readonly Mock<IWorkspaceConfigurationProvider> _workspaces = new();
    private readonly Mock<IWorkspaceAccessPolicy> _access = new();
    private readonly Mock<IDataSetConfigurationProvider> _dataSets = new();

    private static readonly WorkspaceConfiguration Quakes = new()
    {
        Id = Guid.NewGuid(),
        Name = "Quakes",
        Resources = [new WorkspaceResourceConfiguration { Name = "Events", ResourceType = "DataSet", ResourceId = Guid.NewGuid() }],
    };

    private WorkspaceReadService Service()
        => new(_workspaces.Object, _access.Object, _dataSets.Object, Mock.Of<IDataSetVariationConfigurationProvider>());

    private static Result Cancelled() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult();

    [Fact]
    public async Task ACancelledReadDecisionPassesUpFromTheNamedRead()
    {
        _workspaces.Setup(p => p.Get("Quakes", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IWorkspaceImplementationConfiguration>.Succeeded(Quakes));
        _access.Setup(a => a.MayReadItems(Quakes, "DataSet", It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());

        var result = await Service().Readable("Quakes", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task ACancelledReadDecisionPassesUpFromTheList()
    {
        _workspaces.Setup(p => p.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IWorkspaceImplementationConfiguration>>.Succeeded([Quakes]));
        _access.Setup(a => a.MayReadItems(Quakes, "DataSet", It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());

        var result = await Service().Readable(TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task ACancelledDataSetReadPassesUpAndLeavesNothingOut()
    {
        _dataSets.Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IDataSetImplementationConfiguration>());

        var result = await Service().DataSets(Quakes, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }
}
