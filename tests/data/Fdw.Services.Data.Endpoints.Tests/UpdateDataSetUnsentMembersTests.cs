using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Clients.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// A data set update changes only what it states (FDW-8005): every member of the request, and of a source or a field it restates, that is not
/// sent keeps the stored value, through the route and through the client's serialized payload; clearing is stated; a mapping list that leaves a
/// field unmapped is refused. The providers are stand-ins, so what is asserted is what is handed to be saved.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "DataSets.FDW8005")]
public sealed class UpdateDataSetUnsentMembersTests
{
    private static readonly Guid DataSetId = Guid.Parse("80050000-0000-0000-0000-000000000001");
    private static readonly Guid FieldId = Guid.Parse("80050000-0000-0000-0000-000000000002");
    private static readonly Guid SourceId = Guid.Parse("80050000-0000-0000-0000-000000000003");
    private static readonly Guid MappingId = Guid.Parse("80050000-0000-0000-0000-000000000004");
    private static readonly Guid ContainerId = Guid.Parse("80050000-0000-0000-0000-000000000005");
    private static readonly Guid OtherDataSetId = Guid.Parse("80050000-0000-0000-0000-000000000006");

    private readonly Mock<IDataSetConfigurationProvider> _dataSets = new();
    private IDataSetImplementationConfiguration? _saved;

    private sealed class Route(IDataSetConfigurationProvider dataSets, ICategoryConfigurationProvider categories, IDataStoreConfigurationProvider stores)
        : UpdateDataSetEndpointBase(NullLogger<UpdateDataSetEndpointBase>.Instance, dataSets, categories, stores)
    {
        public Task<Result<DataSetDetailResponse>> Patch(UpdateDataSetRequest request) => SaveUpdatedDataSet(request, CancellationToken.None);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnUpdateThatRestatesAFieldAndASourceAndNothingElseKeepsEveryStoredValue(bool throughTheClient)
    {
        var request = throughTheClient
            ? await Sent(new UpdateDataSetPayload
            {
                Fields = [new CreateDataSetFieldRequest { Name = "OrderId" }, new CreateDataSetFieldRequest { Name = "Margin" }],
                Sources = [new CreateDataSetSourcePayload { SourceName = "Orders" }],
            })
            : new UpdateDataSetRequest
            {
                Name = "Sales",
                Fields = [new CreateDataSetFieldRequest { Name = "OrderId" }, new CreateDataSetFieldRequest { Name = "Margin" }],
                Sources = [new CreateDataSetSourceRequest { SourceName = "Orders" }],
            };

        var patched = await Patch(Stored(), request);

        patched.HasSucceeded(out _).ShouldBeTrue(patched.CurrentMessage);
        var saved = _saved.ShouldBeOfType<SimpleDataSetConfiguration>();
        var stored = Stored();
        saved.RecordTypeName.ShouldBe("SaleRecord");
        var caching = saved.Caching.ShouldNotBeNull();
        caching.Enabled.ShouldBeTrue();
        caching.DurationMinutes.ShouldBe(7);
        caching.KeyPattern.ShouldBe("sales-{name}");
        saved.KeyFields.ShouldHaveSingleItem().KeyType.ShouldBe("Natural");
        (saved.Description, saved.DisplayName, saved.Abbreviation, saved.ClassificationId, saved.Version, saved.SourceDataSetName)
            .ShouldBe(("All sales", "Sales", "SAL", 7, "1.2", "SalesBase"));
        saved.Filters.ShouldHaveSingleItem().Value.ShouldBe("1");
        saved.Aggregates.ShouldHaveSingleItem().AggregateColumnName.ShouldBe("Orders");

        saved.Fields.Single(f => f.Name == "Margin").CalculationName.ShouldBe("Margin");
        var field = saved.Fields.Single(f => f.Name == "OrderId");
        var kept = stored.Fields[0];
        field.Id.ShouldBe(FieldId);
        (field.Description, field.ClassificationId, field.DatumTypeId, field.TypeName, field.Role)
            .ShouldBe((kept.Description, kept.ClassificationId, kept.DatumTypeId, kept.TypeName, kept.Role));
        (field.IsKey, field.IsNullable, field.IsRequired, field.IsIndexed, field.IsFilterable, field.IsJoinKey)
            .ShouldBe((true, false, true, true, true, true));
        (field.MaxLength, field.DefaultValue, field.Ordinal).ShouldBe((10, "0", 3));

        var source = saved.Sources.ShouldHaveSingleItem();
        var was = stored.Sources[0];
        source.Id.ShouldBe(SourceId);
        (source.DataStoreName, source.PathValue, source.ContainerName, source.ConnectionName, source.ConnectionType)
            .ShouldBe((was.DataStoreName, was.PathValue, was.ContainerName, was.ConnectionName, was.ConnectionType));
        (source.SourceKind, source.Priority, source.SupportsPredicatePushdown, source.IsPrimary).ShouldBe(("DataStore", 2, true, true));
        (source.ContainerId, source.SourceDataSetId, source.SourceDataSetName).ShouldBe((ContainerId, OtherDataSetId, "Other"));
        (source.MapperTypeName, source.HttpEndpoint, source.HttpMethod, source.FilePath, source.FileFormat)
            .ShouldBe(("Mapper", "https://example.invalid", "GET", "orders.csv", "Csv"));
        source.RecordSelector.ShouldBe("$.orders");
        source.Mappings.ShouldHaveSingleItem().Id.ShouldBe(MappingId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEmptyRecordTypeNameClearsItAndACachingBlockKeepsWhatItLeavesOut(bool throughTheClient)
    {
        var request = throughTheClient
            ? await Sent(new UpdateDataSetPayload { RecordTypeName = string.Empty, Caching = new DataSetCachingPayload { DurationMinutes = 9 } })
            : new UpdateDataSetRequest { Name = "Sales", RecordTypeName = string.Empty, Caching = new DataSetCachingPayload { DurationMinutes = 9 } };

        var patched = await Patch(Stored(), request);

        patched.HasSucceeded(out _).ShouldBeTrue(patched.CurrentMessage);
        var saved = _saved.ShouldNotBeNull();
        saved.RecordTypeName.ShouldBeEmpty();
        var caching = saved.Caching.ShouldNotBeNull();
        (caching.Enabled, caching.DurationMinutes, caching.KeyPattern).ShouldBe((true, 9, "sales-{name}"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEmptyMappingListThatLeavesAFieldUnmappedIsRefusedOnASimpleDataSet(bool throughTheClient)
    {
        var request = throughTheClient
            ? await Sent(new UpdateDataSetPayload { Sources = [new CreateDataSetSourcePayload { SourceName = "Orders", FieldMappings = [] }] })
            : new UpdateDataSetRequest { Name = "Sales", Sources = [new CreateDataSetSourceRequest { SourceName = "Orders", FieldMappings = [] }] };

        var patched = await Patch(Stored(), request);

        patched.IsFailure.ShouldBeTrue();
        patched.Code!.Code.ShouldBe("DATASETS-20042");
        patched.CurrentMessage.ShouldNotBeNull().ShouldContain("field 'OrderId'");
        _saved.ShouldBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnUpdateOfAJoinedDataSetKeepsItsJoinsAndHowItsSourcesAreRead(bool throughTheClient)
    {
        var request = throughTheClient
            ? await Sent(new UpdateDataSetPayload
            {
                Sources = [new CreateDataSetSourcePayload { SourceName = "Orders" }, new CreateDataSetSourcePayload { SourceName = "Customers" }],
            })
            : new UpdateDataSetRequest
            {
                Name = "Sales",
                Sources = [new CreateDataSetSourceRequest { SourceName = "Orders" }, new CreateDataSetSourceRequest { SourceName = "Customers" }],
            };

        var patched = await Patch(JoinedSet(), request);

        patched.HasSucceeded(out _).ShouldBeTrue(patched.CurrentMessage);
        var saved = _saved.ShouldBeOfType<FederatedDataSetConfiguration>();
        saved.SourceCombination.ShouldBe("Join");
        saved.FederationStrategy.ShouldBe("Parallel");
        saved.FederationOptions.ShouldHaveSingleItem().OptionValue.ShouldBe("2");
        saved.Joins.ShouldHaveSingleItem().JoinType.ShouldBe("Inner");
        saved.Sources.ShouldAllBe(source => source.Mappings.Count == 1);
    }

    [Fact]
    public async Task AnEmptyMappingListThatLeavesAFieldUnmappedIsRefusedOnAFederatedJoin()
    {
        var patched = await Patch(JoinedSet(), new UpdateDataSetRequest
        {
            Name = "Sales",
            Sources = [new CreateDataSetSourceRequest { SourceName = "Orders" }, new CreateDataSetSourceRequest { SourceName = "Customers", FieldMappings = [] }],
        });

        patched.IsFailure.ShouldBeTrue();
        patched.Code!.Code.ShouldBe("DATASETS-20042");
        patched.CurrentMessage.ShouldNotBeNull().ShouldContain("field 'Region'");
        _saved.ShouldBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheClearListClearsTheMembersThatHaveNoEmptyValue(bool throughTheClient)
    {
        var request = throughTheClient
            ? await Sent(new UpdateDataSetPayload
            {
                Fields = [new CreateDataSetFieldRequest { Name = "OrderId", Clear = ["maxLength", "defaultValue"] }],
                Sources = [new CreateDataSetSourcePayload { SourceName = "Orders", Clear = ["containerId", "sourceDataSetId"] }],
            })
            : new UpdateDataSetRequest
            {
                Name = "Sales",
                Fields = [new CreateDataSetFieldRequest { Name = "OrderId", Clear = ["maxLength", "defaultValue"] }],
                Sources = [new CreateDataSetSourceRequest { SourceName = "Orders", Clear = ["containerId", "sourceDataSetId"] }],
            };

        var patched = await Patch(Stored(), request);

        patched.HasSucceeded(out _).ShouldBeTrue(patched.CurrentMessage);
        var saved = _saved.ShouldNotBeNull();
        var field = saved.Fields.ShouldHaveSingleItem();
        field.MaxLength.ShouldBeNull();
        field.DefaultValue.ShouldBeNull();
        var source = saved.Sources.ShouldHaveSingleItem();
        source.ContainerId.ShouldBeNull();
        source.SourceDataSetId.ShouldBeNull();
        source.SourceDataSetName.ShouldBeNull();
    }

    [Theory]
    [InlineData("role", null, "DATASETS-20046")]
    [InlineData("maxLength", 4, "DATASETS-20047")]
    public async Task AClearListThatCannotBeFollowedIsRefusedAndNothingIsSaved(string member, int? maxLength, string code)
    {
        var patched = await Patch(Stored(), new UpdateDataSetRequest
        {
            Name = "Sales",
            Fields = [new CreateDataSetFieldRequest { Name = "OrderId", Clear = [member], MaxLength = maxLength }],
        });

        patched.IsFailure.ShouldBeTrue();
        patched.Code!.Code.ShouldBe(code);
        patched.CurrentMessage.ShouldNotBeNull().ShouldContain(member);
        if (string.Equals(code, "DATASETS-20046", StringComparison.Ordinal))
            patched.CurrentMessage.ShouldNotBeNull().ShouldContain("maxLength, defaultValue");
        _saved.ShouldBeNull();
    }

    [Theory]
    [InlineData("priority", false, "DATASETS-20046")]
    [InlineData("containerId", true, "DATASETS-20047")]
    public async Task ASourcesClearListThatCannotBeFollowedIsRefusedAndNothingIsSaved(string member, bool alsoSent, string code)
    {
        var patched = await Patch(Stored(), new UpdateDataSetRequest
        {
            Name = "Sales",
            Sources = [new CreateDataSetSourceRequest { SourceName = "Orders", Clear = [member], ContainerId = alsoSent ? ContainerId : null }],
        });

        patched.IsFailure.ShouldBeTrue();
        patched.Code!.Code.ShouldBe(code);
        patched.CurrentMessage.ShouldNotBeNull().ShouldContain(member);
        if (!alsoSent)
            patched.CurrentMessage.ShouldNotBeNull().ShouldContain("containerId, sourceDataSetId");
        _saved.ShouldBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEmptyTextClearsATextThatMayBeAbsent(bool throughTheClient)
    {
        List<CreateDataSetFieldRequest> fields =
        [
            new() { Name = "OrderId", Description = string.Empty, Role = string.Empty },
            new() { Name = "Margin", CalculationName = string.Empty },
        ];
        var request = throughTheClient
            ? await Sent(new UpdateDataSetPayload
            {
                Fields = fields,
                Sources =
                [
                    new CreateDataSetSourcePayload
                    {
                        SourceName = "Orders", MapperTypeName = string.Empty, HttpEndpoint = string.Empty, HttpMethod = string.Empty,
                        FilePath = string.Empty, FileFormat = string.Empty,
                    },
                ],
            })
            : new UpdateDataSetRequest
            {
                Name = "Sales",
                Fields = fields,
                Sources =
                [
                    new CreateDataSetSourceRequest
                    {
                        SourceName = "Orders", MapperTypeName = string.Empty, HttpEndpoint = string.Empty, HttpMethod = string.Empty,
                        FilePath = string.Empty, FileFormat = string.Empty,
                    },
                ],
            };

        var patched = await Patch(Stored(), request);

        patched.HasSucceeded(out _).ShouldBeTrue(patched.CurrentMessage);
        var saved = _saved.ShouldNotBeNull();
        var field = saved.Fields.Single(f => f.Name == "OrderId");
        field.Description.ShouldBeNull();
        field.Role.ShouldBeNull();
        saved.Fields.Single(f => f.Name == "Margin").CalculationName.ShouldBeNull();
        var source = saved.Sources.ShouldHaveSingleItem();
        source.MapperTypeName.ShouldBeNull();
        source.HttpEndpoint.ShouldBeNull();
        source.HttpMethod.ShouldBeNull();
        source.FilePath.ShouldBeNull();
        source.FileFormat.ShouldBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMappingSentWithoutItsOrdinalIsRefused(bool throughTheClient)
    {
        List<DataSetFieldMappingPayload> mappings = [new() { DataSetFieldName = "OrderId", SourceFieldName = "Id" }];
        var request = throughTheClient
            ? await Sent(new UpdateDataSetPayload { Sources = [new CreateDataSetSourcePayload { SourceName = "Orders", FieldMappings = mappings }] })
            : new UpdateDataSetRequest { Name = "Sales", Sources = [new CreateDataSetSourceRequest { SourceName = "Orders", FieldMappings = mappings }] };

        var patched = await Patch(Stored(), request);

        patched.IsFailure.ShouldBeTrue();
        patched.Code!.Code.ShouldBe("DATASETS-20017");
        patched.CurrentMessage.ShouldNotBeNull().ShouldContain("ordinal");
        _saved.ShouldBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAggregateSentWithoutItsOrdinalIsRefused(bool throughTheClient)
    {
        var patched = await Patch(Stored(), await Aggregated(throughTheClient, ordinal: null));

        patched.IsFailure.ShouldBeTrue();
        patched.Code!.Code.ShouldBe("DATASETS-20017");
        patched.CurrentMessage.ShouldNotBeNull().ShouldContain("ordinal");
        _saved.ShouldBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AReplacedAggregateListKeepsTheOrdinalEachItemStates(bool throughTheClient)
    {
        var patched = await Patch(Stored(), await Aggregated(throughTheClient, ordinal: 2));

        patched.HasSucceeded(out _).ShouldBeTrue(patched.CurrentMessage);
        _saved.ShouldBeOfType<SimpleDataSetConfiguration>().Aggregates.ShouldHaveSingleItem().Ordinal.ShouldBe(2);
    }

    [Fact]
    public void ANewDataSetWithAMappingOrAnAggregateWithoutItsOrdinalIsRefused()
    {
        var mapped = new CreateDataSetRequest
        {
            Name = "Sales",
            Fields = [new CreateDataSetFieldRequest { Name = "OrderId", IsNullable = false, IsFilterable = true }],
            Sources =
            [
                new CreateDataSetSourceRequest
                {
                    SourceName = "Orders", DataStoreName = "Sales", SourceKind = "DataStore", Priority = 1, SupportsPredicatePushdown = true,
                    FieldMappings = [new DataSetFieldMappingPayload { DataSetFieldName = "OrderId", SourceFieldName = "Id" }],
                },
            ],
        };
        var aggregated = new CreateDataSetRequest
        {
            Name = "Sales",
            Aggregates = [new CreateDataSetAggregateRequest { AggregateColumnName = "Orders", AggregateFunctionName = "Count", InputFieldName = "OrderId", GroupByFieldNames = "OrderId" }],
        };

        foreach (var request in new[] { mapped, aggregated })
        {
            var built = DataSetConfigurationFactory.Create(
                request, "Simple", null, DataSetOwner.OfUser(Guid.NewGuid()), new DataSetRequestValues("Sales", NullLogger.Instance), NullLogger<UpdateDataSetUnsentMembersTests>.Instance);

            built.IsFailure.ShouldBeTrue();
            built.Code!.Code.ShouldBe("DATASETS-20017");
            built.CurrentMessage.ShouldNotBeNull().ShouldContain("ordinal");
        }
    }

    [Fact]
    public async Task AKeyAlreadyThereKeepsItsTypeWhenTheKeyListIsSent()
    {
        var stored = Stored();
        stored.Fields.Add(new DataSetFieldConfiguration { Name = "Line", TypeName = "Int32", IsKey = true, Ordinal = 4 });

        var patched = await Patch(stored, await Sent(new UpdateDataSetPayload
        {
            KeyFields = [new DataSetKeyFieldPayload { KeyName = "OrderId" }, new DataSetKeyFieldPayload { KeyName = "Line", KeyType = "Surrogate" }],
        }));

        patched.HasSucceeded(out var patchedValue).ShouldBeTrue(patched.CurrentMessage);
        _saved.ShouldNotBeNull().KeyFields.Select(key => (key.KeyName, key.KeyType)).ShouldBe([("OrderId", "Natural"), ("Line", "Surrogate")]);
        patchedValue.ShouldNotBeNull().KeyFields.Select(key => (key.KeyName, key.KeyType))
            .ShouldBe([("OrderId", (string?)"Natural"), ("Line", "Surrogate")]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AKeyAlreadyThereTakesTheTypeThatIsSent(bool throughTheClient)
    {
        var patched = await Patch(Stored(), await Keyed(throughTheClient, "OrderId", "Surrogate"));

        patched.HasSucceeded(out _).ShouldBeTrue(patched.CurrentMessage);
        _saved.ShouldNotBeNull().KeyFields.ShouldHaveSingleItem().KeyType.ShouldBe("Surrogate");
    }

    [Theory]
    [InlineData(false, "Line", null)]
    [InlineData(true, "Line", null)]
    [InlineData(false, "Line", "Foreign")]
    [InlineData(true, "Line", "Foreign")]
    [InlineData(false, "OrderId", "Nonsense")]
    public async Task AKeyWithoutATypeItMayHaveIsRefusedListingTheTypes(bool throughTheClient, string keyName, string? keyType)
    {
        var patched = await Patch(Stored(), await Keyed(throughTheClient, keyName, keyType));

        patched.IsFailure.ShouldBeTrue();
        patched.Code!.Code.ShouldBe("DATASETS-20048");
        patched.CurrentMessage.ShouldNotBeNull().ShouldContain("one of: Natural, Surrogate");
        _saved.ShouldBeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Join")]
    public void ANewDataSetWhoseKeyStatesNoTypeItMayHaveIsRefused(string? keyType)
    {
        var built = DataSetConfigurationFactory.Create(
            new CreateDataSetRequest { Name = "Sales", KeyFields = [new DataSetKeyFieldPayload { KeyName = "OrderId", KeyType = keyType }] },
            "Simple", null, DataSetOwner.OfUser(Guid.NewGuid()), new DataSetRequestValues("Sales", NullLogger.Instance), NullLogger<UpdateDataSetUnsentMembersTests>.Instance);

        built.IsFailure.ShouldBeTrue();
        built.Code!.Code.ShouldBe("DATASETS-20048");
    }

    [Fact]
    public void ANewDataSetFromTheClientsPayloadKeepsTheTypeEachKeyStates()
    {
        var payload = new CreateDataSetPayload
        {
            Name = "Sales",
            KeyFields = [new DataSetKeyFieldPayload { KeyName = "OrderId", KeyType = "Natural" }, new DataSetKeyFieldPayload { KeyName = "Line", KeyType = "Surrogate" }],
            Fields =
            [
                new CreateDataSetFieldRequest { Name = "OrderId", IsKey = true, IsNullable = false, IsFilterable = true },
                new CreateDataSetFieldRequest { Name = "Line", IsKey = true, IsNullable = false, IsFilterable = true },
            ],
        };

        var built = DataSetConfigurationFactory.Create(
            Received<CreateDataSetRequest>(JsonSerializer.Serialize(payload, JsonSerializerOptions.Web)), "Simple", null, DataSetOwner.OfUser(Guid.NewGuid()),
            new DataSetRequestValues("Sales", NullLogger.Instance), NullLogger<UpdateDataSetUnsentMembersTests>.Instance);

        built.HasSucceeded(out var builtValue).ShouldBeTrue(built.CurrentMessage);
        builtValue!.KeyFields.Select(key => (key.KeyName, key.KeyType, key.Ordinal)).ShouldBe([("OrderId", "Natural", 0), ("Line", "Surrogate", 1)]);
    }

    [Fact]
    public void TheOldFormOfTheKeysIsRefusedByTheRequest() =>
        Should.Throw<JsonException>(() => Received<UpdateDataSetRequest>("""{"keyFields":["OrderId"]}"""));

    [Fact]
    public void ANewDataSetFromTheClientsPayloadTakesTheDeclaredValuesOfWhatItMayLeaveOut()
    {
        var payload = new CreateDataSetPayload
        {
            Name = "Sales",
            Fields = [new CreateDataSetFieldRequest { Name = "OrderId", IsNullable = false, IsFilterable = true }],
            Sources =
            [
                new CreateDataSetSourcePayload
                {
                    SourceName = "Orders", DataStoreName = "Sales", SourceKind = "DataStore", Priority = 1, SupportsPredicatePushdown = true,
                },
            ],
        };
        var request = Received<CreateDataSetRequest>(JsonSerializer.Serialize(payload, JsonSerializerOptions.Web));

        var built = DataSetConfigurationFactory.Create(
            request, "Simple", null, DataSetOwner.OfUser(Guid.NewGuid()), new DataSetRequestValues("Sales", NullLogger.Instance), NullLogger<UpdateDataSetUnsentMembersTests>.Instance);

        built.HasSucceeded(out var builtValue).ShouldBeTrue(built.CurrentMessage);
        var field = builtValue!.Fields.ShouldHaveSingleItem();
        field.ClassificationId.ShouldBe(new DataSetFieldConfiguration().ClassificationId);
        field.DatumTypeId.ShouldBe(new DataSetFieldConfiguration().DatumTypeId);
        field.TypeName.ShouldBeEmpty();
        builtValue.Sources.ShouldHaveSingleItem().Mappings.ShouldBeEmpty();
    }

    [Fact]
    public void ANewFieldThatDoesNotStateWhetherItIsFilterableIsRefused()
    {
        var mapped = DataSetQueryHelper.MapFields(
            [new CreateDataSetFieldRequest { Name = "OrderId", IsNullable = false }], [], new DataSetRequestValues("Sales", NullLogger.Instance));

        mapped.IsFailure.ShouldBeTrue();
        mapped.CurrentMessage.ShouldNotBeNull().ShouldContain("isFilterable");
    }

    // An update that replaces the keys with one, as the route's request or as the client's payload.
    private static async Task<UpdateDataSetRequest> Keyed(bool throughTheClient, string keyName, string? keyType)
    {
        List<DataSetKeyFieldPayload> keys = [new() { KeyName = keyName, KeyType = keyType }];
        return throughTheClient
            ? await Sent(new UpdateDataSetPayload { KeyFields = keys })
            : new UpdateDataSetRequest { Name = "Sales", KeyFields = keys };
    }

    // An update that replaces the aggregates with one, as the route's request or as the client's payload.
    private static async Task<UpdateDataSetRequest> Aggregated(bool throughTheClient, int? ordinal)
    {
        List<CreateDataSetAggregateRequest> aggregates =
        [
            new() { AggregateColumnName = "Orders", AggregateFunctionName = "Count", InputFieldName = "OrderId", GroupByFieldNames = "OrderId", Ordinal = ordinal },
        ];
        return throughTheClient
            ? await Sent(new UpdateDataSetPayload { Aggregates = aggregates })
            : new UpdateDataSetRequest { Name = "Sales", Aggregates = aggregates };
    }

    // What the route receives for a payload the API client sends: the client serializes with JsonContent's defaults, and the route binds the
    // body to its request and the name from the address.
    private static async Task<UpdateDataSetRequest> Sent(UpdateDataSetPayload payload)
    {
        using var content = JsonContent.Create(payload);
        var request = Received<UpdateDataSetRequest>(await content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        request.Name = "Sales";
        return request;
    }

    private static TRequest Received<TRequest>(string body)
        where TRequest : class
        => JsonSerializer.Deserialize<TRequest>(body, JsonSerializerOptions.Web).ShouldNotBeNull();

    private async Task<Result<DataSetDetailResponse>> Patch(IDataSetImplementationConfiguration stored, UpdateDataSetRequest request)
    {
        _dataSets
            .Setup(p => p.Get(stored.Name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataSetImplementationConfiguration>.Succeeded(stored));
        _dataSets
            .Setup(p => p.Update(It.IsAny<IDataSetImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<IDataSetImplementationConfiguration, string, string, string, CancellationToken>((saved, _, _, _, _) => _saved = saved)
            .ReturnsAsync(Result.Succeeded());
        return await new Route(_dataSets.Object, NoCategories(), Stores()).Patch(request);
    }

    private static SimpleDataSetConfiguration Stored() => new()
    {
        Id = DataSetId,
        Name = "Sales",
        Implementation = "Simple",
        RecordTypeName = "SaleRecord",
        Description = "All sales",
        DisplayName = "Sales",
        Abbreviation = "SAL",
        ClassificationId = 7,
        Version = "1.2",
        SourceDataSetName = "SalesBase",
        Filters = [new DataSetFilterConditionConfiguration { FieldName = "OrderId", Operator = "Equal", Value = "1", DataType = "Int32", Ordinal = 0 }],
        Aggregates = [new DataSetAggregateConfiguration { AggregateColumnName = "Orders", AggregateFunctionName = "Count", InputFieldName = "OrderId" }],
        Caching = new CachingConfiguration { Enabled = true, DurationMinutes = 7, KeyPattern = "sales-{name}" },
        KeyFields = [new DataSetKeyFieldConfiguration { KeyName = "OrderId", KeyType = "Natural", Ordinal = 0 }],
        Fields =
        [
            new DataSetFieldConfiguration
            {
                Id = FieldId, Name = "OrderId", Description = "The order", ClassificationId = 7, DatumTypeId = 5, TypeName = "Int32", Role = "Key",
                IsKey = true, IsRequired = true, IsIndexed = true, IsFilterable = true, IsJoinKey = true, MaxLength = 10, DefaultValue = "0", Ordinal = 3,
            },
            new DataSetFieldConfiguration { Name = "Margin", TypeName = "Decimal", CalculationName = "Margin" },
        ],
        Sources =
        [
            new DataSetSourceConfiguration
            {
                Id = SourceId, Name = "Orders", SourceName = "Orders", DataStoreName = "Sales", PathValue = "dbo", ContainerName = "Order",
                ConnectionName = "SalesDb", ConnectionType = "Relational", ContainerId = ContainerId, SourceKind = "DataStore", Priority = 2,
                SupportsPredicatePushdown = true, IsPrimary = true, SourceDataSetId = OtherDataSetId, SourceDataSetName = "Other",
                MapperTypeName = "Mapper", HttpEndpoint = "https://example.invalid", HttpMethod = "GET", FilePath = "orders.csv", FileFormat = "Csv",
                RecordSelector = "$.orders",
                Mappings = [new DataSetFieldMappingConfiguration { Id = MappingId, Name = "OrderId", LogicalFieldName = "OrderId", PhysicalFieldName = "Id" }],
            },
        ],
    };

    private static FederatedDataSetConfiguration JoinedSet() => new()
    {
        Id = DataSetId,
        Name = "Sales",
        Implementation = "Federated",
        SourceCombination = "Join",
        FederationStrategy = "Parallel",
        FederationOptions = [new DataSetFederationOptionConfiguration { OptionName = "MaxParallelReads", OptionValue = "2" }],
        Fields = [new DataSetFieldConfiguration { Name = "OrderId" }, new DataSetFieldConfiguration { Name = "Region" }],
        Sources = [Joined("Orders", "Sales", "OrderId"), Joined("Customers", "Crm", "Region")],
        Joins =
        [
            new DataSetJoinConfiguration
            {
                LeftSourceName = "Orders", RightSourceName = "Customers", JoinType = "Inner", Ordinal = 1,
                Columns = [new DataSetJoinColumnConfiguration { LeftFieldName = "OrderId", RightFieldName = "Region" }],
            },
        ],
    };

    private static DataSetSourceConfiguration Joined(string name, string store, string field) => new()
    {
        Name = name,
        SourceName = name,
        DataStoreName = store,
        SourceKind = "DataStore",
        Mappings = [new DataSetFieldMappingConfiguration { LogicalFieldName = field, PhysicalFieldName = "Id" }],
    };

    private static IDataStoreConfigurationProvider Stores()
    {
        var stores = new Mock<IDataStoreConfigurationProvider>(MockBehavior.Strict);
        foreach (var name in new List<string> { "Sales", "Crm" })
        {
            var id = Guid.NewGuid();
            stores.Setup(s => s.Get(name, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(Mock.Of<IDataStoreImplementationConfiguration>(c => c.Id == id)));
        }

        return stores.Object;
    }

    private static ICategoryConfigurationProvider NoCategories()
    {
        var categories = new Mock<ICategoryConfigurationProvider>();
        categories
            .Setup(c => c.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DomainQuery query, CancellationToken _) => Result<ConfigurationPage<CategoryDomainConfiguration>>.Succeeded(new ConfigurationPage<CategoryDomainConfiguration>(query.Skip, query.Take, false, _ => NoRows())));
        return categories.Object;
    }

    private static async IAsyncEnumerable<CategoryDomainConfiguration> NoRows()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        yield break;
    }
}
