using Fdw.Protocols.Tds;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Protocols.Tds.Tests;

/// <summary>
/// Reading a client's LOGIN7: every field at its offset, the password de-obfuscated, and the flags that
/// decide whether the login is one this server accepts.
/// </summary>
public sealed class Login7RequestTests
{
    [Fact]
    public void EveryFieldIsReadFromItsOffset()
    {
        var login = Login7Request.Parse(new Login7Payload().Build(), NullLogger<Login7RequestTests>.Instance);

        login.HasSucceeded(out var loginValue).ShouldBeTrue();
        loginValue!.TdsVersion.ShouldBe(TdsVersions.Tds74);
        loginValue.PacketSize.ShouldBe(8000);
        loginValue.HostName.ShouldBe("WORKSTATION");
        loginValue.UserName.ShouldBe("vendor");
        loginValue.ApplicationName.ShouldBe("Microsoft SQL Server Management Studio");
        loginValue.ServerName.ShouldBe("fdwsql");
        loginValue.ClientInterfaceName.ShouldBe("Core Microsoft SqlClient Data Provider");
        loginValue.Database.ShouldBe("Warehouse");
        loginValue.UsesIntegratedSecurity.ShouldBeFalse();
        loginValue.ChangesPassword.ShouldBeFalse();
        loginValue.HasFeatureExtension.ShouldBeFalse();
    }

    [Theory]
    [InlineData("S3cret!")]
    [InlineData("pässwörd with spaces")]
    [InlineData("")]
    public void ThePasswordIsDeobfuscated(string password)
    {
        var login = Login7Request.Parse(new Login7Payload { Password = password }.Build(), NullLogger<Login7RequestTests>.Instance);

        login.ShouldHaveSucceeded()!.Password.ShouldBe(password);
    }

    [Fact]
    public void ThePasswordIsNeverInTheLoginsText()
    {
        var login = Login7Request.Parse(new Login7Payload { Password = "hunter2-secret" }.Build(), NullLogger<Login7RequestTests>.Instance);

        login.ShouldHaveSucceeded()!.ToString().ShouldNotContain("hunter2-secret");
    }

    [Fact]
    public void IntegratedSecurityAndAPasswordChangeAreSeen()
    {
        var login = Login7Request.Parse(new Login7Payload { IntegratedSecurity = true, ChangePassword = "new-one" }.Build(), NullLogger<Login7RequestTests>.Instance);

        login.ShouldHaveSucceeded()!.UsesIntegratedSecurity.ShouldBeTrue();
        login.ShouldHaveSucceeded().ChangesPassword.ShouldBeTrue();
    }

    [Fact]
    public void RequestedFeaturesAreRead()
    {
        var login = Login7Request.Parse(
            new Login7Payload { Features = [Login7Request.FederatedAuthenticationFeature, 0x0A] }.Build(), NullLogger<Login7RequestTests>.Instance);

        login.ShouldHaveSucceeded()!.HasFeatureExtension.ShouldBeTrue();
        login.ShouldHaveSucceeded().Requests(Login7Request.FederatedAuthenticationFeature).ShouldBeTrue();
        login.ShouldHaveSucceeded().Requests(0x0A).ShouldBeTrue();
        login.ShouldHaveSucceeded().Requests(0x04).ShouldBeFalse();
    }

    [Fact]
    public void APayloadShorterThanTheFixedPartIsRefused()
    {
        Login7Request.Parse(new byte[40], NullLogger<Login7RequestTests>.Instance).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void AFieldThatRunsPastTheEndIsRefused()
    {
        var payload = new Login7Payload().Build();
        payload[42] = 0xFF;
        payload[43] = 0x7F;

        Login7Request.Parse(payload, NullLogger<Login7RequestTests>.Instance).IsFailure.ShouldBeTrue();
    }
}
