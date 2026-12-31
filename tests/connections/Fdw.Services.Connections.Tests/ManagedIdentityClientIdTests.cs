using System;
using System.Collections.Generic;
using System.Text.Json;
using Fdw.Services.Connections.MsSql;
using Fdw.Services.Connections.MsSql.Authentication;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.Tests;

/// <summary>A SQL Server connection names which managed identity it signs in as by an optional client id.</summary>
public class ManagedIdentityClientIdTests
{
    private const string ClientId = "3f2504e0-4f89-41d3-9a0c-0305e82c3301";

    private static Dictionary<string, string?> Values(string mode, params (string Key, string? Value)[] more)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (mode.Length > 0)
            values["AzureAdMode"] = mode;

        foreach (var (key, value) in more)
            values[key] = value;

        return values;
    }

    private static SqlConnectionStringBuilder Built(string method, IReadOnlyDictionary<string, string?> values)
    {
        var builder = new SqlConnectionStringBuilder { DataSource = "db", InitialCatalog = "Ops" };
        var applied = MsSqlAuthenticationTypes.ByName(method).ApplyAuthentication(builder, values, null, NullLogger.Instance);
        applied.IsSuccess.ShouldBeTrue(applied.CurrentMessage);
        return builder;
    }

    [Theory]
    [InlineData("ManagedIdentity", "", SqlAuthenticationMethod.ActiveDirectoryDefault)]
    [InlineData("EntraId", "ManagedIdentity", SqlAuthenticationMethod.ActiveDirectoryManagedIdentity)]
    [InlineData("EntraId", "MSI", SqlAuthenticationMethod.ActiveDirectoryManagedIdentity)]
    public void WithNoClientIdTheConnectionStringIsAsBefore(string method, string mode, SqlAuthenticationMethod expected)
        => Built(method, Values(mode)).ConnectionString
            .ShouldBe(new SqlConnectionStringBuilder { DataSource = "db", InitialCatalog = "Ops", Authentication = expected }.ConnectionString);

    [Theory]
    [InlineData("ManagedIdentity", "")]
    [InlineData("EntraId", "ManagedIdentity")]
    [InlineData("EntraId", "MSI")]
    public void AClientIdSignsInAsTheManagedIdentityItNames(string method, string mode)
    {
        var builder = Built(method, Values(mode, ("ClientId", ClientId)));

        builder.Authentication.ShouldBe(SqlAuthenticationMethod.ActiveDirectoryManagedIdentity);
        builder.UserID.ShouldBe(ClientId);
    }

    [Theory]
    [InlineData("ManagedIdentity", "", "")]
    [InlineData("ManagedIdentity", "", null)]
    [InlineData("ManagedIdentity", "", "the-loader")]
    [InlineData("EntraId", "ManagedIdentity", "")]
    [InlineData("EntraId", "MSI", "the-loader")]
    public void AClientIdThatIsNoneIsRefusedNamingTheProperty(string method, string mode, string? clientId)
    {
        var type = MsSqlAuthenticationTypes.ByName(method);
        var values = Values(mode, ("ClientId", clientId));

        type.Validate(values, NullLogger.Instance).CurrentMessage.ShouldNotBeNull().ShouldContain("ClientId");
        type.ValidateNames(values, NullLogger.Instance).IsFailure.ShouldBeTrue();
        type.ApplyAuthentication(new SqlConnectionStringBuilder(), values, null, NullLogger.Instance).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void AServicePrincipalKeepsItsOwnRuleForTheClientId()
        => MsSqlAuthenticationTypes.ByName("EntraId").ValidateNames(Values("SPN", ("ClientId", "the-loader")), NullLogger.Instance).IsSuccess.ShouldBeTrue();

    [Theory]
    [InlineData("ManagedIdentity", "")]
    [InlineData("EntraId", "ManagedIdentity")]
    [InlineData("EntraId", "MSI")]
    public void AConnectionWithAClientIdStillActsAsTheHost(string method, string mode)
        => MsSqlAuthenticationTypes.ByName(method).UsesHostIdentity(Values(mode, ("ClientId", ClientId))).ShouldBeTrue();

    [Fact]
    public void AClientIdIsAValueTheMethodExpects()
        => MsSqlAuthenticationTypes.ByName("ManagedIdentity").UnexpectedProperties(["clientid"]).ShouldBeEmpty();

    [Fact]
    public void EachConnectionDeclaredInAFileReadsItsOwnClientIdAndSharesNoPool()
    {
        const string other = "9b2d1a54-7c53-4d8e-8a3e-0d8f6f9d5c02";
        var declared = JsonSerializer.Deserialize<List<MsSqlConnectionConfiguration>>(
            $$$"""
            [
              {"Server":"db","Database":"Ops","AuthenticationType":"ManagedIdentity","AdditionalProperties":{"ClientId":"{{{ClientId}}}"}},
              {"Server":"db","Database":"Ops","AuthenticationType":"ManagedIdentity","AdditionalProperties":{"ClientId":"{{{other}}}"}},
              {"Server":"db","Database":"Ops","AuthenticationType":"ManagedIdentity"}
            ]
            """).ShouldNotBeNull();

        var built = declared.ConvertAll(connection => Built(connection.AuthenticationType, new Dictionary<string, string?>(connection.AdditionalProperties, StringComparer.OrdinalIgnoreCase)));

        built.ConvertAll(builder => builder.UserID).ShouldBe([ClientId, other, string.Empty]);
        built.ConvertAll(builder => builder.ConnectionString).ShouldBeUnique();
    }
}
