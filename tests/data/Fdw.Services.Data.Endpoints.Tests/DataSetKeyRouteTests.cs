using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Clients.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// FDW-8187: the create and update routes refuse keys that do not follow the fields marked as key, and an update that leaves the key marks and
/// keys alone is not judged.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "DataSets.FDW8187")]
public sealed class DataSetKeyRouteTests
{
    private IDataSetImplementationConfiguration? _saved;

    private sealed class CreateRoute(
        IDataSetConfigurationProvider dataSets, ICategoryConfigurationProvider categories, IAuthenticationContextAccessor caller, IDataStoreConfigurationProvider stores)
        : CreateDataSetEndpointBase(NullLogger<CreateDataSetEndpointBase>.Instance, dataSets, categories, caller, stores)
    {
        public Task<Result<DataSetDetailResponse>> Post(CreateDataSetRequest request) => CreateDataSet(request, CancellationToken.None);
    }

    private sealed class UpdateRoute(IDataSetConfigurationProvider dataSets, ICategoryConfigurationProvider categories, IDataStoreConfigurationProvider stores)
        : UpdateDataSetEndpointBase(NullLogger<UpdateDataSetEndpointBase>.Instance, dataSets, categories, stores)
    {
        public Task<Result<DataSetDetailResponse>> Patch(UpdateDataSetRequest request) => SaveUpdatedDataSet(request, CancellationToken.None);
    }

    // OrderId and Line are marked as key; Margin is not.
    [Theory]
    [InlineData("OrderId,Line,Margin", "DATASETKEY-20001")]
    [InlineData("OrderId,OrderId,Line", "DATASETKEY-20002")]
    [InlineData("OrderId", "DATASETKEY-20003")]
    public async Task TheCreateRouteRefusesKeysThatDoNotFollowTheMarks(string keys, string code)
    {
        var caller = new Mock<IAuthenticationContextAccessor>();
        caller.Setup(accessor => accessor.Current).Returns(Mock.Of<IAuthenticationContext>(context => context.UserId == Guid.NewGuid().ToString("D")));
        // Strict and with nothing set up: a save would throw.
        var dataSets = new Mock<IDataSetConfigurationProvider>(MockBehavior.Strict);
        var route = new CreateRoute(dataSets.Object, NoCategories(), caller.Object, Mock.Of<IDataStoreConfigurationProvider>(MockBehavior.Strict));

        var created = await route.Post(new CreateDataSetRequest
        {
            Name = "Sales",
            Fields =
            [
                new CreateDataSetFieldRequest { Name = "OrderId", IsKey = true, IsNullable = false, IsFilterable = true },
                new CreateDataSetFieldRequest { Name = "Line", IsKey = true, IsNullable = false, IsFilterable = true },
                new CreateDataSetFieldRequest { Name = "Margin", IsNullable = false, IsFilterable = true },
            ],
            KeyFields = Keys(keys),
        });

        created.IsFailure.ShouldBeTrue();
        created.Code!.Code.ShouldBe(code);
    }

    [Theory]
    [InlineData("OrderId,Line,Margin", "DATASETKEY-20001")]
    [InlineData("OrderId,OrderId,Line", "DATASETKEY-20002")]
    [InlineData("OrderId", "DATASETKEY-20003")]
    public async Task TheUpdateRouteRefusesKeysThatDoNotFollowTheMarks(string keys, string code)
    {
        var patched = await Patch(new UpdateDataSetRequest { Name = "Sales", KeyFields = Keys(keys) });

        patched.IsFailure.ShouldBeTrue();
        patched.Code!.Code.ShouldBe(code);
        _saved.ShouldBeNull();
    }

    // The stored set marks Line and holds no key for it: the case above with "OrderId" shows that a stated key list is judged.
    [Fact]
    public async Task AnUpdateThatLeavesTheKeysAloneIsNotJudged()
    {
        var patched = await Patch(new UpdateDataSetRequest { Name = "Sales", Description = "Sales by line" });

        patched.HasSucceeded(out _).ShouldBeTrue(patched.CurrentMessage);
        var saved = _saved.ShouldNotBeNull();
        saved.Description.ShouldBe("Sales by line");
        saved.Fields.Where(field => field.IsKey).Select(field => field.Name).ShouldBe(["OrderId", "Line"]);
        saved.KeyFields.Select(key => (key.KeyName, key.KeyType)).ShouldBe([("OrderId", "Natural")]);
    }

    private static ICategoryConfigurationProvider NoCategories()
    {
        var categories = new Mock<ICategoryConfigurationProvider>();
        categories
            .Setup(c => c.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DomainQuery query, CancellationToken _) => Result<ConfigurationPage<CategoryDomainConfiguration>>.Succeeded(
                new ConfigurationPage<CategoryDomainConfiguration>(query.Skip, query.Take, false, _ => NoRows())));
        return categories.Object;
    }

    private static async IAsyncEnumerable<CategoryDomainConfiguration> NoRows()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        yield break;
    }

    private static List<DataSetKeyFieldPayload> Keys(string names)
        => [.. names.Split(',').Select(name => new DataSetKeyFieldPayload { KeyName = name, KeyType = "Natural" })];

    private async Task<Result<DataSetDetailResponse>> Patch(UpdateDataSetRequest request)
    {
        var stored = new SimpleDataSetConfiguration
        {
            Id = Guid.NewGuid(),
            Name = "Sales",
            Implementation = "Simple",
            RecordTypeName = "SaleRecord",
            Version = "1.0",
            Fields =
            [
                new DataSetFieldConfiguration { Name = "OrderId", TypeName = "Int32", IsKey = true, Ordinal = 0 },
                new DataSetFieldConfiguration { Name = "Line", TypeName = "Int32", IsKey = true, Ordinal = 1 },
                new DataSetFieldConfiguration { Name = "Margin", TypeName = "Decimal", Ordinal = 2 },
            ],
            KeyFields = [new DataSetKeyFieldConfiguration { KeyName = "OrderId", KeyType = "Natural", Ordinal = 0 }],
        };
        var dataSets = new Mock<IDataSetConfigurationProvider>();
        dataSets
            .Setup(p => p.Get(stored.Name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataSetImplementationConfiguration>.Succeeded(stored));
        dataSets
            .Setup(p => p.Update(It.IsAny<IDataSetImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<IDataSetImplementationConfiguration, string, string, string, CancellationToken>((saved, _, _, _, _) => _saved = saved)
            .ReturnsAsync(Result.Succeeded());

        return await new UpdateRoute(dataSets.Object, NoCategories(), Mock.Of<IDataStoreConfigurationProvider>(MockBehavior.Strict)).Patch(request);
    }
}
