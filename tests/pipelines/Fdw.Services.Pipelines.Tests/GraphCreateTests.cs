using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>FDW-10939: a new graph is created, so it is never written over the pipeline that has its name.</summary>
public sealed class GraphCreateTests
{
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Organization = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ANewGraphIsCreatedAndNotSaved()
    {
        var graph = new GraphPipelineConfiguration
        {
            Name = "Sample", Implementation = "Graph", LinkCapacity = 2, MaxParallelRuns = 1, OverflowBehavior = "Queue",
            IntendedFlows = [new PipelineIntendedFlowConfiguration { Direction = "Reads", TargetKind = "DataSet", DataSetName = "Orders" }],
        };

        // Strict: a Save or an Update fails the test.
        var pipelines = new Mock<IPipelineConfigurationProvider>(MockBehavior.Strict);
        pipelines.Setup(p => p.Create(It.IsAny<GraphPipelineConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
        pipelines.Setup(p => p.Get("Sample", It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IPipelineImplementationConfiguration>.Success(graph));

        var saved = await GraphSave.Save(
            pipelines.Object, graph, Owner(), null, Mock.Of<IDataSetConfigurationProvider>(), Mock.Of<IDataStoreConfigurationProvider>(), _ => Task.FromResult(true),
            new GraphHostStoreAccess(Mock.Of<IDataStoreProvider>(), null), NullLogger.Instance, TestContext.Current.CancellationToken);

        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
        saved.Value!.OrgId.ShouldBe(Organization);
        pipelines.Verify(p => p.Create(graph, "Pipeline", "Graph", "Sample", It.IsAny<CancellationToken>()), Times.Once);
    }

    private static PipelineOwner Owner()
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.ActiveOrgId).Returns(Organization);
        caller.SetupGet(c => c.ActiveTenantId).Returns(Tenant);
        var scope = new Mock<IOrganizationScope>();
        scope.Setup(s => s.TenantOf("pipelines:write", Organization, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<Guid>.Success(Tenant));
        var organizations = new Mock<IOrganizationConfigurationProvider>();
        organizations.Setup(o => o.Get(Organization, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IOrganizationImplementationConfiguration>.Success(Mock.Of<IOrganizationImplementationConfiguration>(o => o.TenantId == Tenant && o.IsActive)));
        return new PipelineOwner(Mock.Of<IAuthenticationContextAccessor>(a => a.Current == caller.Object), scope.Object, organizations.Object, NullLogger<PipelineOwner>.Instance);
    }
}
