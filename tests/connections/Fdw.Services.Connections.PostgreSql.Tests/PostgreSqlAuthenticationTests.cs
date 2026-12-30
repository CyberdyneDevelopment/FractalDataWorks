using System.Collections.Generic;
using System.Linq;
using Fdw.Services.Connections.PostgreSql.Authentication;
using Fdw.Services.Connections.PostgreSql.Authentication.Types;
using Fdw.Services.Connections.PostgreSql.Results;
using Shouldly;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace Fdw.Services.Connections.PostgreSql.Tests;

/// <summary>
/// Tests for <see cref="PostgreSqlAuthenticationTypes"/>, <see cref="NonePostgreSqlAuthentication"/>,
/// and <see cref="PasswordPostgreSqlAuthentication"/>.
/// </summary>
public class PostgreSqlAuthenticationTests
{
    private static Dictionary<string, string?> Kvp(params (string Key, string? Value)[] pairs)
    {
        var dict = new Dictionary<string, string?>(System.StringComparer.OrdinalIgnoreCase);
        foreach (var p in pairs) dict[p.Key] = p.Value;
        return dict;
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void NoneApplyAuthenticationSetsNothing()
    {
        var auth = new NonePostgreSqlAuthentication();
        var builder = new NpgsqlConnectionStringBuilder();
        var result = auth.ApplyAuthentication(builder, Kvp(), null, NullLogger.Instance);

        result.IsSuccess.ShouldBeTrue();
        builder.ConnectionString.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void PasswordApplyAuthenticationSetsUsernameAndPassword()
    {
        var auth = new PasswordPostgreSqlAuthentication();
        var builder = new NpgsqlConnectionStringBuilder();
        var result = auth.ApplyAuthentication(builder, Kvp(("Username", "testuser"), ("SecretKeyName", "db-password")), "test-password-123", NullLogger.Instance);

        result.IsSuccess.ShouldBeTrue();
        builder.Username.ShouldBe("testuser");
        builder.Password.ShouldBe("test-password-123");
    }

    [Theory]
    [InlineData("login;Integrated Security=true")]
    [InlineData("login;Passfile=other")]
    [InlineData("login=other")]
    [InlineData("login\"quoted")]
    [InlineData("login'quoted")]
    [InlineData("login\nnext")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void ANameThatCarriesASecondSettingIsRefusedAndNothingIsSet(string name)
    {
        var auth = new PasswordPostgreSqlAuthentication();
        var builder = new NpgsqlConnectionStringBuilder();
        var values = Kvp(("Username", name), ("SecretKeyName", "db-password"));

        var applied = auth.ApplyAuthentication(builder, values, "test-password-123", NullLogger.Instance);
        var validation = auth.Validate(values, NullLogger.Instance);

        applied.IsSuccess.ShouldBeFalse();
        applied.Code.ShouldBeSameAs(PostgreSqlResultCodes.ByName("AuthenticationValidationFailed"));
        validation.IsSuccess.ShouldBeFalse();
        builder.ConnectionString.ShouldBeEmpty();
        string.Join("|", applied.Messages.Concat(validation.Messages).Select(message => message.Message)).ShouldNotContain(name);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void APasswordThatCarriesSyntaxIsQuotedAndParsesBackAsOneValue()
    {
        const string password = "pa;ss=word\"it's";
        var builder = new NpgsqlConnectionStringBuilder();

        var result = new PasswordPostgreSqlAuthentication().ApplyAuthentication(builder, Kvp(("Username", "testuser"), ("SecretKeyName", "db-password")), password, NullLogger.Instance);

        result.IsSuccess.ShouldBeTrue();
        var parsed = new NpgsqlConnectionStringBuilder(builder.ConnectionString);
        parsed.Password.ShouldBe(password);
        parsed.Username.ShouldBe("testuser");
        parsed.Keys.Count.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void PasswordApplyAuthenticationOmitsPasswordWhenNotResolved()
    {
        var auth = new PasswordPostgreSqlAuthentication();
        var builder = new NpgsqlConnectionStringBuilder();
        var result = auth.ApplyAuthentication(builder, Kvp(("Username", "testuser"), ("SecretKeyName", "db-password")), null, NullLogger.Instance);

        result.IsSuccess.ShouldBeTrue();
        builder.Username.ShouldBe("testuser");
        builder.ConnectionString.ShouldNotContain("Password", Case.Insensitive);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void PasswordValidateFailsWhenUsernameIsMissing()
    {
        var auth = new PasswordPostgreSqlAuthentication();
        var result = auth.Validate(Kvp(("SecretKeyName", "db-password")), NullLogger.Instance);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage!.ShouldContain("Username is required");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void PasswordValidateFailsWhenSecretKeyNameIsMissing()
    {
        var auth = new PasswordPostgreSqlAuthentication();
        var result = auth.Validate(Kvp(("Username", "testuser")), NullLogger.Instance);

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage!.ShouldContain("SecretKeyName is required");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void PasswordValidateSucceedsWhenAllRequiredPropertiesPresent()
    {
        var auth = new PasswordPostgreSqlAuthentication();
        var result = auth.Validate(Kvp(("Username", "testuser"), ("SecretKeyName", "db-password")), NullLogger.Instance);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataIntegrity")]
    public void NoneRequiredPropertiesIsEmpty()
    {
        var type = PostgreSqlAuthenticationTypes.ByName("None");

        type.RequiredProperties.ShouldBeEmpty();
    }
}
