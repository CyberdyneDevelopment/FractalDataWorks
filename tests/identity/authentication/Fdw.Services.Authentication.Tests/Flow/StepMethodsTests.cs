using System.Threading.Tasks;
using Fdw.Services.Authentication.Flow;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Flow;

/// <summary>
/// The methods a step can prove are read from the authority the step row's settings name, so a step
/// relaying several authorities answers for the one each flow sends the caller to.
/// </summary>
public sealed class StepMethodsTests
{
    [Fact]
    public async Task OfSettingsNamingCorpAnswersCorpMethods()
    {
        var methods = await StepMethods.Of(new TwoAuthorityStep(), TwoAuthorityStep.Settings("corp"), TestContext.Current.CancellationToken);

        methods.ShouldHaveSucceeded().ShouldBe(["mfa"]);
    }

    [Fact]
    public async Task OfSettingsNamingPartnerAnswersPartnerMethods()
    {
        var methods = await StepMethods.Of(new TwoAuthorityStep(), TwoAuthorityStep.Settings("partner"), TestContext.Current.CancellationToken);

        methods.ShouldHaveSucceeded().ShouldBe(["otp"]);
    }

    [Fact]
    public async Task OfNoSettingsReadsWithNullConfiguration()
    {
        var unnamed = await StepMethods.Of(new TwoAuthorityStep(), TestContext.Current.CancellationToken);

        unnamed.IsFailure.ShouldBeTrue();
        unnamed.CurrentMessage!.ShouldContain("name no declared authority");
    }

    [Fact]
    public async Task OfStepThatReadsNoAuthorityAnswersItsDeclaredMethods()
    {
        var step = new HostileStep { AuthenticationMethods = ["pwd"] };

        var methods = await StepMethods.Of(step, TwoAuthorityStep.Settings("corp"), TestContext.Current.CancellationToken);

        methods.ShouldHaveSucceeded().ShouldBe(["pwd"]);
    }
}
