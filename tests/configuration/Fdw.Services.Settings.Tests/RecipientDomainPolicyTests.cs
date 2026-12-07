using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Settings.Tests;

/// <summary>
/// FDW-9245: a message is sent to a recipient a caller states only when the platform administrator's server setting lists its domain. A setting that
/// is not stated, or lists nothing, allows no recipient; a list that cannot be read allows none and says why; an entry that is not a domain refuses
/// every recipient; a recipient that is not an address of the form local-part@domain is refused without being read further.
/// </summary>
public sealed class RecipientDomainPolicyTests
{
    private const string NotAllowed = "SERVICES-20193";
    private const string Malformed = "SERVICES-90191";
    private const string NotAnAddress = "SERVICES-20192";

    // Strict: the policy reads the server tier only, so a read that passes a tenant or a role is not set up and fails the test on the call itself.
    private static RecipientDomainPolicy Policy(IGenericResult<StatedSetting<string>> read)
    {
        var settings = new Mock<IEffectiveSettingsProvider>(MockBehavior.Strict);
        settings
            .Setup(s => s.Read<string>(SettingDefinitions.AllowedRecipientDomains, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(read);
        return new RecipientDomainPolicy(NullLogger<RecipientDomainPolicy>.Instance, settings.Object);
    }

    private static RecipientDomainPolicy Listing(string list)
        => Policy(GenericResult<StatedSetting<string>>.Success(StatedSetting<string>.Of(list)));

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9245")]
    [InlineData("example.com", "oncall@example.com")]
    [InlineData("Example.COM", "oncall@example.com")]
    [InlineData("example.com", "oncall@EXAMPLE.com")]
    [InlineData("corp.example.org, example.com ,ops.example.net", "a.b+c@example.com")]
    public async Task ARecipientAtAListedDomainIsAllowed(string list, string recipient)
    {
        var allowed = await Listing(list).Check(recipient, TestContext.Current.CancellationToken);

        allowed.IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9245")]
    [InlineData("example.com", "oncall@attacker.test")]
    [InlineData("example.com", "oncall@mail.example.com")]
    [InlineData("example.com", "oncall@example.com.attacker.test")]
    [InlineData("mail.example.com", "oncall@example.com")]
    public async Task ARecipientAtADomainTheListDoesNotStateIsRefusedWithTheCodeForIt(string list, string recipient)
    {
        var allowed = await Listing(list).Check(recipient, TestContext.Current.CancellationToken);

        allowed.IsFailure.ShouldBeTrue();
        allowed.Messages.ShouldContain(message => message.Code == NotAllowed);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9245")]
    public async Task AListThatIsNotStatedAllowsNoRecipient()
    {
        var allowed = await Policy(GenericResult<StatedSetting<string>>.Success(StatedSetting<string>.Nothing))
            .Check("oncall@example.com", TestContext.Current.CancellationToken);

        allowed.IsFailure.ShouldBeTrue();
        allowed.Messages.ShouldContain(message => message.Code == NotAllowed);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9245")]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(" , ,")]
    public async Task AListThatStatesNothingAllowsNoRecipient(string list)
    {
        var allowed = await Listing(list).Check("oncall@example.com", TestContext.Current.CancellationToken);

        allowed.IsFailure.ShouldBeTrue();
        allowed.Messages.ShouldContain(message => message.Code == NotAllowed);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9245")]
    [InlineData("*.example.com")]
    [InlineData("example")]
    [InlineData("@example.com")]
    [InlineData("example.com/path")]
    [InlineData("-example.com")]
    [InlineData("example..com")]
    [InlineData("example.com,not a domain")]
    public async Task AnEntryThatIsNotADomainRefusesEveryRecipient(string list)
    {
        var allowed = await Listing(list).Check("oncall@example.com", TestContext.Current.CancellationToken);

        allowed.IsFailure.ShouldBeTrue();
        allowed.Messages.ShouldContain(message => message.Code == Malformed);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9245")]
    [InlineData("")]
    [InlineData("oncall")]
    [InlineData("@example.com")]
    [InlineData("oncall@")]
    [InlineData("on call@example.com")]
    [InlineData("a@example.com,b@attacker.test")]
    [InlineData("a@example.com;b@attacker.test")]
    public async Task ARecipientThatIsNotAnAddressIsRefusedAsOneWithoutReadingTheList(string recipient)
    {
        var allowed = await Listing("example.com").Check(recipient, TestContext.Current.CancellationToken);

        allowed.IsFailure.ShouldBeTrue();
        allowed.Messages.ShouldContain(message => message.Code == NotAnAddress);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9245")]
    public async Task AListThatCannotBeReadAllowsNoRecipientAndPassesTheReadFailureOn()
    {
        var read = GenericResult<StatedSetting<string>>.Failure(new Mock<IGenericMessage>().Object);

        var allowed = await Policy(read).Check("oncall@example.com", TestContext.Current.CancellationToken);

        allowed.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Settings.FDW9245")]
    public async Task TheRefusalNamesTheDomainAndNeverTheLocalPartOrTheList()
    {
        var allowed = await Listing("example.com").Check("sensitive.person@attacker.test", TestContext.Current.CancellationToken);

        var text = string.Join(" ", allowed.Messages.Select(message => message.Message));
        text.ShouldContain("attacker.test");
        text.ShouldNotContain("sensitive.person");
        text.ShouldNotContain("example.com,");
    }
}
