using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataStores.Rest.Results;
using Fdw.Data.SchemaImporters.Abstractions.Configuration;
using Fdw.Results;
using Fdw.Services.Outbound;
using Fdw.Services.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.DataStores.Rest.Tests;

/// <summary>
/// FDW-9292: the OpenAPI and OData schema importers fetch an http address only through the outbound address policy. An address the policy does not allow is refused with the coded
/// <c>SERVICES-20190</c> and no request reaches it; an address it allows is read; an importer built without the policy fetches no http address.
/// </summary>
public sealed class SchemaImporterOutboundAddressTests
{
    private const string Refused = "SERVICES-20190";
    private const string OpenApiDocument = "{\"openapi\":\"3.0.0\",\"info\":{\"title\":\"Items\",\"version\":\"1\"},\"paths\":{\"/items\":{\"get\":{\"operationId\":\"listItems\",\"responses\":{\"200\":{\"description\":\"ok\"}}}}}}";
    private const string ODataMetadata = "<edmx:Edmx Version=\"4.0\" xmlns:edmx=\"http://docs.oasis-open.org/odata/ns/edmx\"><edmx:DataServices><Schema Namespace=\"S\" xmlns=\"http://docs.oasis-open.org/odata/ns/edm\"><EntityType Name=\"Item\"><Key><PropertyRef Name=\"Id\"/></Key><Property Name=\"Id\" Type=\"Edm.Int32\" Nullable=\"false\"/></EntityType><EntityContainer Name=\"C\"><EntitySet Name=\"Items\" EntityType=\"S.Item\"/></EntityContainer></Schema></edmx:DataServices></edmx:Edmx>";
    private static readonly SchemaImporterOptions NoFilters = new() { IncludeExtendedProperties = true };

    private static Mock<IOutboundAddressPolicy> Policy(bool allowed)
    {
        var policy = new Mock<IOutboundAddressPolicy>(MockBehavior.Strict);
        policy
            .Setup(p => p.Check(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Uri address, CancellationToken _) => allowed
                ? Result.Succeeded()
                : Failure.From(
                    ServicesResultCodes.ByName("OutboundAddressNotAllowed"),
                    ResultDetails.Create("address", address.ToString(), "setting", "AllowedOutboundAddresses")));
        return policy;
    }

    private static RestOpenApiSchemaImporter OpenApi(IOutboundAddressPolicy? policy) => new(policy, Mock.Of<ILogger<RestOpenApiSchemaImporter>>());

    private static ODataSchemaImporter OData(IOutboundAddressPolicy? policy) => new(policy, Mock.Of<ILogger<ODataSchemaImporter>>());

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnOpenApiSourceCheckOfAnAddressThatIsNotAllowedIsRefusedAndNoRequestIsSent()
    {
        using var source = new LocalSource(OpenApiDocument, "application/json");

        var result = await OpenApi(Policy(allowed: false).Object).Validate(new Uri(source.BaseAddress, "openapi.json").ToString(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == Refused);
        source.Requests.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnOpenApiImportFromAnAddressThatIsNotAllowedIsRefusedAndNoRequestIsSent()
    {
        using var source = new LocalSource(OpenApiDocument, "application/json");

        var result = await OpenApi(Policy(allowed: false).Object).Import(new Uri(source.BaseAddress, "openapi.json").ToString(), NoFilters, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == Refused);
        source.Requests.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnOpenApiSourceCheckAndImportOfAnAddressThatIsAllowedReadTheAddress()
    {
        using var source = new LocalSource(OpenApiDocument, "application/json");
        var importer = OpenApi(Policy(allowed: true).Object);
        var address = new Uri(source.BaseAddress, "openapi.json").ToString();

        var check = await importer.Validate(address, TestContext.Current.CancellationToken);
        var imported = await importer.Import(address, NoFilters, TestContext.Current.CancellationToken);

        check.HasSucceeded(out var checkValue).ShouldBeTrue();
        checkValue.ShouldBeTrue();
        imported.Messages.ShouldNotContain(m => m.Code == Refused);
        source.Requests.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnOpenApiImporterBuiltWithoutThePolicyFetchesNoHttpAddress()
    {
        using var source = new LocalSource(OpenApiDocument, "application/json");
        var address = new Uri(source.BaseAddress, "openapi.json").ToString();
        var importer = OpenApi(null);

        var check = await importer.Validate(address, TestContext.Current.CancellationToken);
        var imported = await importer.Import(address, NoFilters, TestContext.Current.CancellationToken);

        var required = RestDataStoreResultCodes.ByName("OutboundPolicyRequired").Code;
        check.IsFailure.ShouldBeTrue();
        check.Messages.ShouldContain(m => m.Code == required);
        imported.IsFailure.ShouldBeTrue();
        imported.Messages.ShouldContain(m => m.Code == required);
        source.Requests.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnODataSourceCheckOfAnAddressThatIsNotAllowedIsRefusedAndNoRequestIsSent()
    {
        using var source = new LocalSource(ODataMetadata, "application/xml");

        var result = await OData(Policy(allowed: false).Object).Validate(new Uri(source.BaseAddress, "odata").ToString(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == Refused);
        source.Requests.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnODataImportFromAnAddressThatIsNotAllowedIsRefusedAndNoRequestIsSent()
    {
        using var source = new LocalSource(ODataMetadata, "application/xml");

        var result = await OData(Policy(allowed: false).Object).Import(new Uri(source.BaseAddress, "odata").ToString(), NoFilters, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(m => m.Code == Refused);
        source.Requests.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnODataSourceCheckAndImportOfAnAddressThatIsAllowedReadTheAddress()
    {
        using var source = new LocalSource(ODataMetadata, "application/xml");
        var importer = OData(Policy(allowed: true).Object);
        var address = new Uri(source.BaseAddress, "odata").ToString();

        var check = await importer.Validate(address, TestContext.Current.CancellationToken);
        var imported = await importer.Import(address, NoFilters, TestContext.Current.CancellationToken);

        check.HasSucceeded(out var checkValue).ShouldBeTrue();
        checkValue.ShouldBeTrue();
        imported.Messages.ShouldNotContain(m => m.Code == Refused);
        source.Requests.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnODataImporterBuiltWithoutThePolicyFetchesNoAddress()
    {
        using var source = new LocalSource(ODataMetadata, "application/xml");
        var address = new Uri(source.BaseAddress, "odata").ToString();
        var importer = OData(null);

        var check = await importer.Validate(address, TestContext.Current.CancellationToken);
        var imported = await importer.Import(address, NoFilters, TestContext.Current.CancellationToken);

        var required = RestDataStoreResultCodes.ByName("OutboundPolicyRequired").Code;
        check.IsFailure.ShouldBeTrue();
        check.Messages.ShouldContain(m => m.Code == required);
        imported.IsFailure.ShouldBeTrue();
        imported.Messages.ShouldContain(m => m.Code == required);
        source.Requests.ShouldBe(0);
    }
}
