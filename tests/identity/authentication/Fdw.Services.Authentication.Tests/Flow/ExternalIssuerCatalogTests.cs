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

        set.Value!.Issuers.ShouldBe([TwoAuthorityStep.CorpIssuer, TwoAuthorityStep.PartnerIssuer]);
        set.Value.IsComplete.ShouldBeTrue();
        set.Value.Knows(TwoAuthorityStep.PartnerIssuer).ShouldBeTrue();
    }

    [Fact]
    public async Task ReadSingleAuthorityStepListsItsOneIssuer()
    {
        var catalog = new ExternalIssuerCatalog(() =>
            [("OidcRedirect", new TwoAuthorityStep()), ("ForeignToken", new OneAuthority(GenericResult<string>.Success("https://one.example/")))]);

        var set = await catalog.Read(TestContext.Current.CancellationToken);

        set.Value!.Issuers.ShouldBe([TwoAuthorityStep.CorpIssuer, TwoAuthorityStep.PartnerIssuer, "https://one.example/"]);
        set.Value.IsComplete.ShouldBeTrue();
    }

    [Fact]
    public async Task ReadStepThatCannotStateItsIssuerLeavesTheSetIncomplete()
    {
        var catalog = new ExternalIssuerCatalog(() =>
            [("OidcRedirect", new TwoAuthorityStep()), ("ForeignToken", new OneAuthority(GenericResult<string>.Failure(new GenericMessage("unreadable"))))]);

        var set = await catalog.Read(TestContext.Current.CancellationToken);

        set.Value!.Issuers.ShouldBe([TwoAuthorityStep.CorpIssuer, TwoAuthorityStep.PartnerIssuer]);
        set.Value.IsComplete.ShouldBeFalse();
    }

    [Fact]
    public async Task ReadSameIssuerFromTwoStepsListsItOnce()
    {
        var catalog = new ExternalIssuerCatalog(() =>
            [("OidcRedirect", new TwoAuthorityStep()), ("ForeignToken", new OneAuthority(GenericResult<string>.Success(TwoAuthorityStep.CorpIssuer)))]);

        var set = await catalog.Read(TestContext.Current.CancellationToken);

        set.Value!.Issuers.ShouldBe([TwoAuthorityStep.CorpIssuer, TwoAuthorityStep.PartnerIssuer]);
    }

    /// <summary>A federating step that hands every caller to one authority and implements only the reads that take no settings.</summary>
    private sealed class OneAuthority(IGenericResult<string> issuer) : IFederatingAuthenticationStep
    {
        public Task<IGenericResult<string>> GetAuthorityName(CancellationToken cancellationToken = default)
            => Task.FromResult(GenericResult<string>.Success("One sign-in"));

        public Task<IGenericResult<string>> GetIssuer(CancellationToken cancellationToken = default) => Task.FromResult(issuer);
    }
}
