using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Binding;
using Fdw.Services.Configuration;
using Fdw.Services.ExternalIdentityProviders.Binding;
using Microsoft.Extensions.Logging;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests.Flow;

/// <summary>
/// An operator's invitation binds a pre-created account to the first matching sign-in, once (FDW-910).
/// </summary>
[Trait("Category", "Security")]
public class InvitationRedemptionTests
{
    private const string Issuer = "https://login.example/tenant/v2.0";
    private static readonly Guid VendorId = new("7e7e7e7e-0000-0000-0000-000000000001");
    private static readonly Guid VendorTenant = new("7e7e7e7e-0000-0000-0000-000000000002");

    [Fact]
    public async Task AnOpenInvitationIsRedeemedByTheVerifiedAddressAndBecomesABinding()
    {
        var invitation = Invitation("vendor@partner.example");
        var (binding, identities) = Build(invitation);

        var result = await binding.RedeemInvitation(Issuer, "oid-123", "Vendor@Partner.example", TestContext.Current.CancellationToken);

        var redeemed = result.ShouldHaveSucceeded().ShouldNotBeNull();
        redeemed.Id.ShouldBe(VendorId);
        redeemed.TenantId.ShouldBe(VendorTenant);
        invitation.ExternalSubject.ShouldBe("oid-123");
        invitation.BoundAt.ShouldNotBeNull();
        identities.Verify(i => i.Update(invitation, "ExternalIdentity", "ExternalIdentity", invitation.Name, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ARedeemedInvitationIsNeverMatchedByAddressAgain()
    {
        var redeemed = Invitation("vendor@partner.example");
        redeemed.ExternalSubject = "oid-123";
        var (binding, _) = Build(redeemed);

        var result = await binding.RedeemInvitation(Issuer, "oid-someone-else", "vendor@partner.example", TestContext.Current.CancellationToken);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue.ShouldBeNull();
    }

    [Fact]
    public async Task AnInvitationForAnotherIssuerDoesNotMatch()
    {
        var (binding, _) = Build(Invitation("vendor@partner.example"));

        var result = await binding.RedeemInvitation("https://other.example", "oid-123", "vendor@partner.example", TestContext.Current.CancellationToken);

        result.ShouldHaveSucceeded().ShouldBeNull();
    }

    [Fact]
    public async Task AnInvitationThatCannotBeWrittenRefusesTheSignIn()
    {
        var (binding, identities) = Build(Invitation("vendor@partner.example"));
        identities.Setup(i => i.Update(It.IsAny<IExternalIdentityImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage(Fdw.Messages.MessageSeverity.Error, "write failed", "TEST-81010", "Test")));

        var result = await binding.RedeemInvitation(Issuer, "oid-123", "vendor@partner.example", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages[0].Code.ShouldBe("TEST-81010");
        result.Messages.Count.ShouldBe(2);
    }

    // FDW-6830: a cancel at the write is not InvitationNotRedeemed; the caller gets the cancel whole.
    [Fact]
    public async Task AnInvitationWhoseWriteWasCancelledPassesTheCancelUp()
    {
        var (binding, identities) = Build(Invitation("vendor@partner.example"));
        identities.Setup(i => i.Update(It.IsAny<IExternalIdentityImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult());

        var result = await binding.RedeemInvitation(Issuer, "oid-123", "vendor@partner.example", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeFalse();
        result.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    [Fact]
    public async Task ResolveNeverMatchesAnOpenInvitation()
    {
        // An open invitation has no subject; a subject-less row must not be what an exact lookup finds.
        var (binding, _) = Build(Invitation("vendor@partner.example"));

        var result = await binding.Resolve(Issuer, "oid-123", TestContext.Current.CancellationToken);

        result.ShouldHaveSucceeded().ShouldBeNull();
    }

    [Fact]
    public async Task AFirstUseThatCannotBeRecordedSignsInAndLogsTheReason()
    {
        var bound = Invitation("vendor@partner.example");
        bound.ExternalSubject = "oid-123";
        var lines = new Lines<ExternalIdentityBinding>();
        var (binding, identities) = Build(lines, bound);
        identities.Setup(i => i.Update(It.IsAny<IExternalIdentityImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new Fdw.Messages.GenericMessage("write failed")));

        var result = await binding.Resolve(Issuer, "oid-123", TestContext.Current.CancellationToken);

        result.ShouldHaveSucceeded().ShouldNotBeNull();
        lines.Written.ShouldContain(line => line.Contains("first-use stamp was not recorded", StringComparison.Ordinal) && line.Contains("write failed", StringComparison.Ordinal));
    }

    private static ExternalIdentityConfiguration Invitation(string email) => new()
    {
        Name = ExternalIdentityConfiguration.InvitationName(Issuer, email),
        Issuer = Issuer,
        ExternalSubject = null,
        InvitedEmail = email,
        UserId = VendorId,
        IsActive = true,
    };

    private static (ExternalIdentityBinding Binding, Mock<IExternalIdentityConfigurationProvider> Identities) Build(
        params ExternalIdentityConfiguration[] rows) => Build(null, rows);

    private static (ExternalIdentityBinding Binding, Mock<IExternalIdentityConfigurationProvider> Identities) Build(
        ILogger<ExternalIdentityBinding>? logger, params ExternalIdentityConfiguration[] rows)
    {
        var identities = new Mock<IExternalIdentityConfigurationProvider>();
        identities.Setup(i => i.Get(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IExternalIdentityImplementationConfiguration>>.Succeeded(rows));
        identities.Setup(i => i.Update(It.IsAny<IExternalIdentityImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        var tenants = new Mock<ITenantResolver>();
        tenants.Setup(t => t.LandingFor(VendorId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<Landing>.Succeeded(new Landing(VendorTenant, null)));
        return (new ExternalIdentityBinding(identities.Object, tenants.Object, new AuthenticationContextAccessor(), logger), identities);
    }

    /// <summary>Keeps the text of every log line.</summary>
    private sealed class Lines<T> : ILogger<T>
    {
        public List<string> Written { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Written.Add(formatter(state, exception));
    }
}
