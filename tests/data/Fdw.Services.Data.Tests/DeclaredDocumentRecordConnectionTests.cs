using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.TestDouble;
using Fdw.Services.Data.Configuration;
using Fdw.Services.SecretManagers.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// A declared connection is opened for document records only when the host's <c>configurationSchema.json</c> lists it for them (FDW-10425). Every case reads a schema
/// file from disk with the host's own loader.
/// </summary>
[Trait("Category", "Security")]
public sealed class DeclaredDocumentRecordConnectionTests
{
    private const string Host = "StartupTestHost";

    private readonly Mock<IMockConnectionFactory> _factory = new();
    private readonly Mock<IServiceFactory<IGenericConnection>> _builds;

    public DeclaredDocumentRecordConnectionTests() => _builds = _factory.As<IServiceFactory<IGenericConnection>>();

    // Two connections of a kind that builds, and the roles and purposes a case states.
    private static string Schema(string purposes) => """
        {"ConfigurationSchema":{
          "ConnectionRoles":{"Platform":"Platform","Server":"Platform","Auth":"SignIn"},
          @PURPOSES@
          "Connections":[
            {"Name":"Platform","Implementation":"RecordsProbe","Configuration":{"Root":"platform"}},
            {"Name":"SignIn","Implementation":"RecordsProbe","Configuration":{"Root":"sign-in"}},
            {"Name":"Records","Implementation":"RecordsProbe","Configuration":{"Root":"records"}}]}}
        """.Replace("@PURPOSES@", purposes, StringComparison.Ordinal);

    private static IGenericResult<ConfigurationSchema> Load(string schemaJson)
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"schema-fdw10425-{Guid.NewGuid():N}.json");
        System.IO.File.WriteAllText(path, schemaJson);
        try
        {
            return ConfigurationSchemaLoader.Load(path, NullLogger.Instance);
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    private static ConfigurationSchema Loaded(string purposes)
    {
        var loaded = Load(Schema(purposes));
        loaded.IsSuccess.ShouldBeTrue(loaded.CurrentMessage);
        return loaded.Value.ShouldNotBeNull();
    }

    private DeclaredConnectionProvider Provider(string purposes, IGenericConnection connection)
    {
        _builds.Setup(f => f.Create(It.IsAny<Fdw.Configuration.IGenericConfiguration>()))
            .Returns(GenericResult<IGenericConnection>.Success(connection));
        return new DeclaredConnectionProvider(
            Loaded(purposes),
            new ServiceCollection().AddSingleton(_factory.Object).BuildServiceProvider(),
            new SchemaSecretManagerProvider(new Dictionary<string, ISecretManager>()),
            null);
    }

    // Asks for the connection as the document record stores do.
    private static Task<IGenericResult<IDocumentRecordConnection>> OpenForRecords(DeclaredConnectionProvider provider, string asked)
        => ((IDeclaredDocumentRecordConnectionProvider)provider).Get(asked, TestContext.Current.CancellationToken);

    private void NothingIsBuilt()
        => _builds.Verify(f => f.Create(It.IsAny<Fdw.Configuration.IGenericConfiguration>()), Times.Never);

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("Records")]
    [InlineData("records")]
    public async Task AConnectionListedForDocumentRecordsIsOpened(string asked)
    {
        var connection = Mock.Of<IDocumentRecordConnection>();
        var provider = Provider("""  "ConnectionPurposes":{"DocumentRecords":["Records"]}, """, connection);

        var result = await OpenForRecords(provider, asked);

        provider.Declares(asked).ShouldBeTrue();
        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        result.Value.ShouldBeSameAs(connection);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("", "Records")]
    [InlineData("""  "ConnectionPurposes":{}, """, "Records")]
    [InlineData("""  "ConnectionPurposes":{"DocumentRecords":null}, """, "Records")]
    [InlineData("""  "ConnectionPurposes":{"DocumentRecords":[]}, """, "Records")]
    [InlineData("""  "ConnectionPurposes":{"DocumentRecords":["Records"]}, """, "SignIn")]
    [InlineData("""  "ConnectionPurposes":{"DocumentRecords":["Records"]}, """, "Platform")]
    public async Task ADeclaredConnectionThatIsNotListedIsRefusedAndNotBuilt(string purposes, string asked)
    {
        var provider = Provider(purposes, Mock.Of<IDocumentRecordConnection>());

        var result = await OpenForRecords(provider, asked);

        provider.Declares(asked).ShouldBeTrue();
        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe("DATA-101031");
        NothingIsBuilt();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AListedConnectionOfAKindThatKeepsNoDocumentRecordsIsRefused()
    {
        var provider = Provider("""  "ConnectionPurposes":{"DocumentRecords":["Records"]}, """, Mock.Of<IGenericConnection>());

        var result = await OpenForRecords(provider, "Records");

        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe("DATA-61153");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void AConnectionTheFileDoesNotHoldIsNotDeclared()
        => Provider(string.Empty, Mock.Of<IDocumentRecordConnection>()).Declares("Elsewhere").ShouldBeFalse();

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("")]
    [InlineData("""  "ConnectionPurposes":{"DocumentRecords":["Records"]}, """)]
    [InlineData("""  "ConnectionPurposes":{"DocumentRecords":["Platform"]}, """)]
    public void AHostThatListsItsOwnConnectionsOrNoneStarts(string purposes)
        => ConnectionPurposeDeclaration.Check(Loaded(purposes), Host, NullLogger.Instance).IsSuccess.ShouldBeTrue();

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("Elsewhere", "DATA-61151")]
    [InlineData("", "DATA-61151")]
    [InlineData("SignIn", "DATA-61152")]
    [InlineData("signin", "DATA-61152")]
    public void AHostThatListsAnUndeclaredOrTheSignInConnectionDoesNotStart(string listed, string code)
    {
        var schema = Loaded("""  "ConnectionPurposes":{"DocumentRecords":["@LISTED@"]}, """.Replace("@LISTED@", listed, StringComparison.Ordinal));

        var result = ConnectionPurposeDeclaration.Check(schema, Host, NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe(code);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void APurposeNobodyKnowsIsRefusedWhenTheFileIsRead()
    {
        var loaded = Load(Schema("""  "ConnectionPurposes":{"DocumentRecord":["Records"]}, """));

        loaded.IsFailure.ShouldBeTrue();
        loaded.FirstFailureMessage().ShouldNotBeNull().Message.Code.ShouldBe("DATA-61147");
    }
}
