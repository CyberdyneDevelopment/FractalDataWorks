using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Flow;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Flow;

/// <summary>
/// The issuers a deployment can resolve are every issuer each federating step can prove, so a step
/// that sends different flows to different authorities contributes each of them.
/// </summary>
public sealed class ExternalIssuerCatalogTests
{
    [Fact]
    public async Task ReadStepWithTwoAuthoritiesListsBothIssuers()
    {
        var catalog = new ExternalIssuerCatalog(() => [("OidcRedirect", new TwoAuthorityStep())]);

        var set = await catalog.Read(TestContext.Current.CancellationToken);

        set.ShouldHaveSucceeded().Issuers.ShouldBe([TwoAuthorityStep.CorpIssuer, TwoAuthorityStep.PartnerIssuer]);
        set.ShouldHaveSucceeded().IsComplete.ShouldBeTrue();
        set.ShouldHaveSucceeded().Knows(TwoAuthorityStep.PartnerIssuer).ShouldBeTrue();
    }

    [Fact]
    public async Task ReadSingleAuthorityStepListsItsOneIssuer()
    {
        var catalog = new ExternalIssuerCatalog(() =>
            [("OidcRedirect", new TwoAuthorityStep()), ("ForeignToken", new OneAuthority(Result<string>.Succeeded("https://one.example/")))]);

        var set = await catalog.Read(TestContext.Current.CancellationToken);

        set.ShouldHaveSucceeded().Issuers.ShouldBe([TwoAuthorityStep.CorpIssuer, TwoAuthorityStep.PartnerIssuer, "https://one.example/"]);
        set.ShouldHaveSucceeded().IsComplete.ShouldBeTrue();
    }

    [Fact]
    public async Task ReadStepThatCannotStateItsIssuerLeavesTheSetIncomplete()
    {
        var catalog = new ExternalIssuerCatalog(() =>
            [("OidcRedirect", new TwoAuthorityStep()), ("ForeignToken", new OneAuthority(Failure.From(new GenericMessage("unreadable"))))]);

        var set = await catalog.Read(TestContext.Current.CancellationToken);

        set.ShouldHaveSucceeded().Issuers.ShouldBe([TwoAuthorityStep.CorpIssuer, TwoAuthorityStep.PartnerIssuer]);
        set.ShouldHaveSucceeded().IsComplete.ShouldBeFalse();
    }

    [Fact]
    public async Task ReadSameIssuerFromTwoStepsListsItOnce()
    {
        var catalog = new ExternalIssuerCatalog(() =>
            [("OidcRedirect", new TwoAuthorityStep()), ("ForeignToken", new OneAuthority(Result<string>.Succeeded(TwoAuthorityStep.CorpIssuer)))]);

        var set = await catalog.Read(TestContext.Current.CancellationToken);

        set.ShouldHaveSucceeded().Issuers.ShouldBe([TwoAuthorityStep.CorpIssuer, TwoAuthorityStep.PartnerIssuer]);
    }

    /// <summary>A federating step that hands every caller to one authority and implements only the reads that take no settings.</summary>
    private sealed class OneAuthority(Result<string> issuer) : IFederatingAuthenticationStep
    {
        public Task<Result<string>> GetAuthorityName(CancellationToken cancellationToken = default)
            => Task.FromResult(Result<string>.Succeeded("One sign-in"));

        public Task<Result<string>> GetIssuer(CancellationToken cancellationToken = default) => Task.FromResult(issuer);
    }
}
