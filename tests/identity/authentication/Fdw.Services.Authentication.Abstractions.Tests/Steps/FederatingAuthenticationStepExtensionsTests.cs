using System.Text.Json;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Context;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Multitenancy.Abstractions;

namespace Fdw.Services.Authentication.Abstractions.Tests.Steps;

/// <summary>
/// The reads of a federating or authority-asserting step that take the step row's settings: a step
/// that relays several authorities answers each from the authority its settings name, and any other
/// step answers through the reads that take no settings.
/// </summary>
public sealed class FederatingAuthenticationStepExtensionsTests
{
    private const string Corp = "{\"Authority\":\"corp\"}";
    private const string Partner = "{\"Authority\":\"partner\"}";

    [Fact]
    public async Task GetAuthorityNameConfiguredStepNamesTheAuthorityTheSettingsName()
    {
        IFederatingAuthenticationStep step = new TwoAuthorities();

        (await step.GetAuthorityName(Corp, TestContext.Current.CancellationToken)).Value.ShouldBe("Corp sign-in");
        (await step.GetAuthorityName(Partner, TestContext.Current.CancellationToken)).Value.ShouldBe("Partner sign-in");
    }

    [Fact]
    public async Task GetIssuerConfiguredStepStatesTheIssuerOfTheAuthorityTheSettingsName()
    {
        IFederatingAuthenticationStep step = new TwoAuthorities();

        (await step.GetIssuer(Corp, TestContext.Current.CancellationToken)).Value.ShouldBe("https://corp.example/");
        (await step.GetIssuer(Partner, TestContext.Current.CancellationToken)).Value.ShouldBe("https://partner.example/");
    }

    [Fact]
    public async Task GetIssuersConfiguredStepStatesEveryIssuer()
    {
        IFederatingAuthenticationStep step = new TwoAuthorities();

        var issuers = await step.GetIssuers(TestContext.Current.CancellationToken);

        issuers.Value.ShouldBe(["https://corp.example/", "https://partner.example/"]);
    }

    [Fact]
    public async Task ProvableMethodsConfiguredStepAnswersTheMethodsOfTheAuthorityTheSettingsName()
    {
        IAuthorityAssertingAuthenticationStep step = new TwoAuthorities();

        (await step.ProvableMethods(Corp, TestContext.Current.CancellationToken)).Value.ShouldBe(["mfa"]);
        (await step.ProvableMethods(Partner, TestContext.Current.CancellationToken)).Value.ShouldBe(["otp"]);
    }

    [Fact]
    public async Task UnnamedReadsConfiguredStepWithTwoIssuersFail()
    {
        var step = new TwoAuthorities();

        (await step.GetAuthorityName(TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await step.GetIssuer(TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await step.ProvableMethods(TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task GetAuthorityNameSingleAuthorityStepDelegatesToTheUnnamedRead()
    {
        IFederatingAuthenticationStep step = new OneAuthority(GenericResult<string>.Success("https://one.example/"));

        var name = await step.GetAuthorityName(Corp, TestContext.Current.CancellationToken);

        name.Value.ShouldBe("One sign-in");
    }

    [Fact]
    public async Task GetIssuerSingleAuthorityStepDelegatesToTheUnnamedRead()
    {
        IFederatingAuthenticationStep step = new OneAuthority(GenericResult<string>.Success("https://one.example/"));

        var issuer = await step.GetIssuer(Partner, TestContext.Current.CancellationToken);

        issuer.Value.ShouldBe("https://one.example/");
    }

    [Fact]
    public async Task GetIssuersSingleAuthorityStepIsAOneItemListFromGetIssuer()
    {
        IFederatingAuthenticationStep step = new OneAuthority(GenericResult<string>.Success("https://one.example/"));

        var issuers = await step.GetIssuers(TestContext.Current.CancellationToken);

        issuers.Value.ShouldBe(["https://one.example/"]);
    }

    [Fact]
    public async Task GetIssuersSingleAuthorityStepThatCannotStateItsIssuerFailsWithThatReason()
    {
        IFederatingAuthenticationStep step = new OneAuthority(GenericResult<string>.Failure(new GenericMessage("The authority 'one' could not be read.")));

        var issuers = await step.GetIssuers(TestContext.Current.CancellationToken);

        issuers.IsFailure.ShouldBeTrue();
        issuers.CurrentMessage!.ShouldContain("could not be read");
    }

    [Fact]
    public async Task ProvableMethodsSingleAuthorityStepDelegatesToTheUnnamedRead()
    {
        IAuthorityAssertingAuthenticationStep step = new OneAuthority(GenericResult<string>.Success("https://one.example/"));

        var methods = await step.ProvableMethods(Corp, TestContext.Current.CancellationToken);

        methods.Value.ShouldBe(["pwd"]);
    }

    /// <summary>Relays one of two authorities, on different issuers, by the <c>Authority</c> its settings name.</summary>
    private sealed class TwoAuthorities : IConfiguredFederatingAuthenticationStep, IConfiguredAuthorityAssertingAuthenticationStep
    {
        private static readonly Dictionary<string, (string Name, string Issuer, string[] Methods)> Authorities = new(StringComparer.Ordinal)
        {
            ["corp"] = ("Corp sign-in", "https://corp.example/", ["mfa"]),
            ["partner"] = ("Partner sign-in", "https://partner.example/", ["otp"]),
        };

        public string Name => "TwoAuthorities";

        public IReadOnlyList<IContextElement> Requires => [];

        public IReadOnlyList<IContextElement> Contributes => [ContextElements.Subject];

        public IReadOnlyList<string> AuthenticationMethods => [];

        public Task<IGenericResult<string>> GetAuthorityName(CancellationToken cancellationToken = default) => Task.FromResult(Ambiguous<string>());

        public Task<IGenericResult<string>> GetIssuer(CancellationToken cancellationToken = default) => Task.FromResult(Ambiguous<string>());

        public Task<IGenericResult<IReadOnlyList<string>>> ProvableMethods(CancellationToken cancellationToken = default)
            => Task.FromResult(Ambiguous<IReadOnlyList<string>>());

        public Task<IGenericResult<string>> GetAuthorityName(string? configuration, CancellationToken cancellationToken = default)
            => Task.FromResult(Named(configuration) is { } a ? GenericResult<string>.Success(a.Name) : Unnamed<string>());

        public Task<IGenericResult<string>> GetIssuer(string? configuration, CancellationToken cancellationToken = default)
            => Task.FromResult(Named(configuration) is { } a ? GenericResult<string>.Success(a.Issuer) : Unnamed<string>());

        public Task<IGenericResult<IReadOnlyList<string>>> GetIssuers(CancellationToken cancellationToken = default)
            => Task.FromResult(GenericResult<IReadOnlyList<string>>.Success([.. Authorities.Values.Select(a => a.Issuer)]));

        public Task<IGenericResult<IReadOnlyList<string>>> ProvableMethods(string? configuration, CancellationToken cancellationToken = default)
            => Task.FromResult(Named(configuration) is { } a ? GenericResult<IReadOnlyList<string>>.Success(a.Methods) : Unnamed<IReadOnlyList<string>>());

        public Task<IGenericResult<StepOutcome>> Execute(AuthenticationContext context, ITenantProvider tenants, ITenantAccess access, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        private static (string Name, string Issuer, string[] Methods)? Named(string? configuration)
            => configuration is not null
                && JsonDocument.Parse(configuration).RootElement.TryGetProperty("Authority", out var authority)
                && authority.GetString() is { } name
                && Authorities.TryGetValue(name, out var found)
                ? found
                : null;

        private static IGenericResult<T> Ambiguous<T>() => GenericResult<T>.Failure(new GenericMessage("The authorities disagree on the issuer."));

        private static IGenericResult<T> Unnamed<T>() => GenericResult<T>.Failure(new GenericMessage("The settings name no declared authority."));
    }

    /// <summary>Relays one authority whatever its settings say, and implements only the reads that take no settings.</summary>
    private sealed class OneAuthority(IGenericResult<string> issuer) : IFederatingAuthenticationStep, IAuthorityAssertingAuthenticationStep
    {
        public string Name => "OneAuthority";

        public IReadOnlyList<IContextElement> Requires => [];

        public IReadOnlyList<IContextElement> Contributes => [ContextElements.Subject];

        public IReadOnlyList<string> AuthenticationMethods => [];

        public Task<IGenericResult<string>> GetAuthorityName(CancellationToken cancellationToken = default)
            => Task.FromResult(GenericResult<string>.Success("One sign-in"));

        public Task<IGenericResult<string>> GetIssuer(CancellationToken cancellationToken = default) => Task.FromResult(issuer);

        public Task<IGenericResult<IReadOnlyList<string>>> ProvableMethods(CancellationToken cancellationToken = default)
            => Task.FromResult(GenericResult<IReadOnlyList<string>>.Success(["pwd"]));

        public Task<IGenericResult<StepOutcome>> Execute(AuthenticationContext context, ITenantProvider tenants, ITenantAccess access, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
