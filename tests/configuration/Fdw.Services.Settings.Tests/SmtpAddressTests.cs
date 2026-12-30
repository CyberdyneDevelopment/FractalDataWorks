using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Settings.Tests;

/// <summary>
/// FDW-9245: the e-mail server a channel sends through is an address like any other the host calls: it is listed as smtp://host:port in the
/// platform administrator's server setting and judged by the same policy, so there is one list and one check.
/// </summary>
public sealed class SmtpAddressTests
{
    private const string NotAllowed = "SERVICES-20190";
    private const string Malformed = "SERVICES-90190";

    private static Uri Address(Result<Uri> address)
    {
        address.HasSucceeded(out var uri).ShouldBeTrue(address.CurrentMessage);
        return uri.ShouldNotBeNull();
    }

    private static OutboundAddressPolicy Listing(string list)
    {
        var settings = new Mock<IEffectiveSettingsProvider>(MockBehavior.Strict);
        settings
            .Setup(s => s.Read<string>(SettingDefinitions.AllowedOutboundAddresses, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<string>>.Succeeded(StatedSetting<string>.Of(list)));
        return new OutboundAddressPolicy(NullLogger<OutboundAddressPolicy>.Instance, settings.Object);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9245")]
    public async Task AnEmailServerTheListStatesIsAllowed()
    {
        var address = SmtpAddresses.Of("mail.example.com", 587, NullLogger.Instance);

        address.IsSuccess.ShouldBeTrue();
        var allowed = await Listing("https://site.api.espn.com:443,smtp://mail.example.com:587").Check(Address(address), TestContext.Current.CancellationToken);
        allowed.IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9245")]
    [InlineData("smtp://mail.example.com:25")]
    [InlineData("smtp://other.example.com:587")]
    [InlineData("https://mail.example.com:587")]
    [InlineData("ftp://mail.example.com:21")]
    public async Task AnEmailServerOnADifferentPortHostOrSchemeIsRefused(string list)
    {
        var address = SmtpAddresses.Of("mail.example.com", 587, NullLogger.Instance);

        var allowed = await Listing(list).Check(Address(address), TestContext.Current.CancellationToken);

        allowed.IsFailure.ShouldBeTrue();
        allowed.Messages.ShouldContain(message => message.Code == NotAllowed);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9245")]
    public async Task AnHttpEntryDoesNotAllowAnEmailServerOfTheSameHostAndPort()
    {
        var address = SmtpAddresses.Of("mail.example.com", 443, NullLogger.Instance);

        var allowed = await Listing("https://mail.example.com:443").Check(Address(address), TestContext.Current.CancellationToken);

        allowed.IsFailure.ShouldBeTrue();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9245")]
    [InlineData("smtp://mail.example.com")]
    [InlineData("smtp://mail.example.com/path:587")]
    public async Task AnEntryThatIsNotAnAddressOfAKnownSchemeStillRefusesEveryAddress(string list)
    {
        var address = SmtpAddresses.Of("mail.example.com", 587, NullLogger.Instance);

        var allowed = await Listing(list).Check(Address(address), TestContext.Current.CancellationToken);

        allowed.IsFailure.ShouldBeTrue();
        allowed.Messages.ShouldContain(message => message.Code == Malformed);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9245")]
    [InlineData(null, 587)]
    [InlineData("", 587)]
    [InlineData("  ", 587)]
    [InlineData("mail.example.com", 0)]
    [InlineData("mail.example.com", 70000)]
    [InlineData("mail example.com", 587)]
    public void AHostAndPortThatDoNotFormAnAddressAreRefusedAsNotAllowed(string? host, int port)
    {
        var address = SmtpAddresses.Of(host, port, NullLogger.Instance);

        address.IsFailure.ShouldBeTrue();
        address.Messages.ShouldContain(message => message.Code == NotAllowed);
    }
}
