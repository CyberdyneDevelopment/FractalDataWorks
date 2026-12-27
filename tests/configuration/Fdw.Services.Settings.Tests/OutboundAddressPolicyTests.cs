using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Settings.Tests;

/// <summary>
/// FDW-9221: an address a caller states is called only when the platform administrator's server setting lists its scheme, host and port. A setting
/// that is not stated, or lists nothing, allows no address; a list that cannot be read allows none and says why; an entry that is not an address
/// refuses every address. The entry * allows every address (FDW-9896).
/// </summary>
public sealed class OutboundAddressPolicyTests
{
    private const string NotAllowed = "SERVICES-20190";
    private const string Malformed = "SERVICES-90190";

    // Strict: the policy reads the server tier only, so a read that passes a tenant or a role is not set up and fails the test on the call itself.
    private static OutboundAddressPolicy Policy(IGenericResult<StatedSetting<string>> read)
    {
        var settings = new Mock<IEffectiveSettingsProvider>(MockBehavior.Strict);
        settings
            .Setup(s => s.Read<string>(SettingDefinitions.AllowedOutboundAddresses, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(read);
        return new OutboundAddressPolicy(NullLogger<OutboundAddressPolicy>.Instance, settings.Object);
    }

    private static OutboundAddressPolicy Listing(string list)
        => Policy(GenericResult<StatedSetting<string>>.Success(StatedSetting<string>.Of(list)));

    private static OutboundAddressPolicy Stating(StatedSetting<string> nothing)
        => Policy(GenericResult<StatedSetting<string>>.Success(nothing));

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9221")]
    [InlineData("https://site.api.espn.com:443", "https://site.api.espn.com/apis/site/v2/sports/football/nfl/teams")]
    [InlineData("http://127.0.0.1:5060", "http://127.0.0.1:5060/api/v1/")]
    [InlineData("https://SITE.api.espn.com:443", "https://site.api.espn.com:443/")]
    [InlineData("http://127.0.0.1:5060, http://127.0.0.1:5068 ,http://127.0.0.1:5072", "http://127.0.0.1:5068/api/v1/pipelines")]
    [InlineData("smtp://mail.example.com:587", "smtp://mail.example.com:587")]
    public async Task AnAddressTheListStatesIsAllowed(string list, string address)
    {
        var allowed = await Listing(list).Check(new Uri(address), TestContext.Current.CancellationToken);

        allowed.IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9896")]
    [InlineData("*", "https://statsapi.mlb.com/")]
    [InlineData("*", "http://10.20.30.40/")]
    [InlineData(" * ", "smtp://mail.example.com:25")]
    [InlineData("http://127.0.0.1:5060,*", "http://169.254.169.254/")]
    public async Task AListThatStatesAnAsteriskAllowsEveryAddress(string list, string address)
    {
        var allowed = await Listing(list).Check(new Uri(address), TestContext.Current.CancellationToken);

        allowed.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9896")]
    public async Task AnEntryThatIsNotAnAddressRefusesEveryAddressEvenWithAnAsterisk()
    {
        var allowed = await Listing("*,loopback").Check(new Uri("https://site.api.espn.com/"), TestContext.Current.CancellationToken);

        allowed.IsFailure.ShouldBeTrue();
        allowed.Messages.ShouldContain(message => message.Code == Malformed);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9221")]
    public async Task AListThatIsNotStatedAllowsNoAddress()
    {
        var allowed = await Stating(StatedSetting<string>.Nothing).Check(new Uri("https://site.api.espn.com/"), TestContext.Current.CancellationToken);

        allowed.IsFailure.ShouldBeTrue();
        allowed.Messages.ShouldContain(message => message.Code == NotAllowed);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9221")]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(" , ,")]
    public async Task AListThatStatesNothingAllowsNoAddress(string list)
    {
        var allowed = await Listing(list).Check(new Uri("https://site.api.espn.com/"), TestContext.Current.CancellationToken);

        allowed.IsFailure.ShouldBeTrue();
        allowed.Messages.ShouldContain(message => message.Code == NotAllowed);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9221")]
    [InlineData("https://statsapi.mlb.com/")]           // a host the list does not state
    [InlineData("http://10.20.30.40/")]                // an address literal inside the host's network
    [InlineData("http://169.254.169.254/")]             // a link-local address
    [InlineData("http://127.0.0.1:5061/")]              // the listed host on another port
    [InlineData("http://site.api.espn.com/")]           // the listed host on another scheme
    [InlineData("smtp://site.api.espn.com:443")]        // the listed host and port on a scheme the list does not state
    [InlineData("https://source.internal.example/")] // a name that resolves inside the host's network and is not listed
    public async Task AnAddressTheListDoesNotStateIsRefusedWhateverItResolvesTo(string address)
    {
        var allowed = await Listing("https://site.api.espn.com:443,http://127.0.0.1:5060").Check(new Uri(address), TestContext.Current.CancellationToken);

        allowed.IsFailure.ShouldBeTrue();
        allowed.Messages.ShouldContain(message => message.Code == NotAllowed);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Settings.FDW9221")]
    public async Task ARefusalStatesTheAddressAndNeverTheList()
    {
        var allowed = await Listing("https://site.api.espn.com:443").Check(new Uri("http://10.20.30.40:8080/x?token=1"), TestContext.Current.CancellationToken);

        allowed.IsFailure.ShouldBeTrue();
        allowed.CurrentMessage.ShouldNotBeNull().ShouldContain("http://10.20.30.40:8080");
        allowed.CurrentMessage.ShouldNotContain("espn");
        allowed.CurrentMessage.ShouldNotContain("token");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9221")]
    [InlineData("loopback")]
    [InlineData("127.0.0.1")]
    [InlineData("http://127.0.0.1")]
    [InlineData("://127.0.0.1:5060")]
    [InlineData("1http://127.0.0.1:5060")]
    [InlineData("smtp://:25")]
    [InlineData("http://127.0.0.1:0")]
    [InlineData("http://127.0.0.1:99999")]
    [InlineData("http://127.0.0.1:5060/path")]
    public async Task AnEntryThatIsNotASchemeHostAndPortRefusesEveryAddressEvenOneAnotherEntryStates(string entry)
    {
        var allowed = await Listing("https://site.api.espn.com:443," + entry).Check(new Uri("https://site.api.espn.com/"), TestContext.Current.CancellationToken);

        allowed.IsFailure.ShouldBeTrue();
        allowed.Messages.ShouldContain(message => message.Code == Malformed);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9221")]
    public async Task AListThatCannotBeReadAllowsNoAddressAndPassesTheFailureUp()
    {
        var failed = GenericResult<StatedSetting<string>>.Failure(new GenericMessage("the store is down"));

        var allowed = await Policy(failed).Check(new Uri("https://site.api.espn.com/"), TestContext.Current.CancellationToken);

        allowed.IsFailure.ShouldBeTrue();
        allowed.CurrentMessage.ShouldBe("the store is down");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9244")]
    [InlineData("https://site.api.espn.com/apis/site/v2/", "https://site.api.espn.com/other/path?page=2")]
    [InlineData("http://127.0.0.1:5060/api/v1/", "http://127.0.0.1:5060/x")]
    [InlineData("https://SITE.api.espn.com/", "https://site.api.espn.com:443/x")]
    public void ARequestOnTheConnectionsOwnSchemeHostAndPortIsBound(string connection, string requested)
    {
        var bound = Listing("https://site.api.espn.com:443").CheckBound(new Uri(connection), new Uri(requested));

        bound.IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9244")]
    [InlineData("https://site.api.espn.com/", "https://evil.example.com/x")]
    [InlineData("https://site.api.espn.com/", "http://site.api.espn.com/x")]
    [InlineData("https://site.api.espn.com/", "https://site.api.espn.com:8443/x")]
    [InlineData("http://127.0.0.1:5060/", "http://127.0.0.1:5068/x")]
    public void ARequestOnAnotherSchemeHostOrPortIsNotBoundAndTheRefusalStatesBothAddressesAndNoPath(string connection, string requested)
    {
        var bound = Listing("https://site.api.espn.com:443").CheckBound(new Uri(connection), new Uri(requested + "?token=1"));

        bound.IsFailure.ShouldBeTrue();
        bound.Messages.ShouldContain(message => message.Code == "SERVICES-20191");
        bound.CurrentMessage.ShouldNotBeNull().ShouldNotContain("token");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Settings.FDW9221")]
    public void TheListIsAServerSettingOnlyAPlatformAdministratorWrites()
    {
        SettingDefinitions.TryGet(SettingDefinitions.AllowedOutboundAddresses, out var definition).ShouldBeTrue();

        definition.PlatformAdministratorOnly.ShouldBeTrue();
        definition.DataType.ShouldBe("String");
    }
}
