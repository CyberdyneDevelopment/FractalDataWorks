using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// FDW-10034: a data store created with containers is given all of them, and a container that is refused refuses the create wherever it sits in the request. A check that
/// passes is a success and no refusal: read as one, it ended the checks at the first container and the store was saved with none of its containers.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "DataIntegrity")]
public sealed class CreateDataStoreTreeTests
{
    private sealed class CreateProbe() : CreateDataStoreEndpointBase<DataStoreImplementationConfiguration>(
        NullLogger<CreateDataStoreEndpointBase<DataStoreImplementationConfiguration>>.Instance,
        new Mock<IDataStoreConfigurationProvider>(MockBehavior.Strict).Object,
        new Mock<IConnectionConfigurationProvider>(MockBehavior.Strict).Object,
        new Mock<ISchemaInformationService>(MockBehavior.Strict).Object)
    {
        public Result CallApplyTree(DataStoreImplementationConfiguration target, IList<CreateDataStorePathRequest> paths)
            => ApplyTree(target, paths, "MsSql", null);

        // Why these throw: the tree is put on a configuration the test made, so neither is reached.
        protected override DataStoreImplementationConfiguration CreateConfiguration(CreateDataStoreRequest request, Guid? connectionId)
            => throw new InvalidOperationException("The tree is applied to the configuration the test made.");

        protected override DataStoreDetailResponse MapToDetail(DataStoreImplementationConfiguration savedConfig, CreateDataStoreRequest request)
            => throw new InvalidOperationException("The tree is applied to the configuration the test made.");
    }

    private static CreateDataStorePathContainerRequest Container(string name, Guid id) => new()
    {
        Id = id,
        Name = name,
        ContainerType = "Table",
        Fields = [new CreateDataStoreContainerFieldRequest { Name = "Id", DataType = "Guid" }],
    };

    [Fact]
    public void EveryContainerOfTheRequestIsPutOnTheDataStore()
    {
        var target = new DataStoreImplementationConfiguration { Name = "warehouse" };

        var result = new CreateProbe().CallApplyTree(target,
        [
            new CreateDataStorePathRequest { Name = "sales", Containers = [Container("Orders", Guid.NewGuid()), Container("Lines", Guid.NewGuid())] },
            new CreateDataStorePathRequest { Name = "ref", Containers = [Container("Region", Guid.NewGuid())] },
        ]);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        target.Paths.SelectMany(path => path.Containers).Select(container => container.Name).ShouldBe(["Orders", "Lines", "Region"]);
    }

    [Fact]
    public void AContainerThatIsRefusedRefusesTheCreateWhenAnEarlierOnePasses()
    {
        var target = new DataStoreImplementationConfiguration { Name = "warehouse" };

        var result = new CreateProbe().CallApplyTree(target,
            [new CreateDataStorePathRequest { Name = "sales", Containers = [Container("Orders", Guid.NewGuid()), Container("Lines", Guid.Empty)] }]);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Lines");
        target.Paths.ShouldBeEmpty();
    }
}
