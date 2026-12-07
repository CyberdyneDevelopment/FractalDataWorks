using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Escalation;
using Fdw.Operations.Escalation;
using Fdw.Results;
using Fdw.Services.Outbound;
using Fdw.Services.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Operations.Tests.Escalation;

/// <summary>
/// FDW-9245: an enabled escalation policy is saved only when the host may send to every recipient of every level. A mailbox is judged by its domain,
/// a webhook by its address, an integration key not at all; a recipient of a type no one holds is refused; a disabled policy sends nothing and is not judged.
/// </summary>
public sealed class EscalationRecipientAdmissionTests
{
    private static Mock<IOutboundAddressPolicy> Addresses(params string[] allowed)
    {
        var policy = new Mock<IOutboundAddressPolicy>(MockBehavior.Strict);
        policy
            .Setup(p => p.Check(It.IsAny<System.Uri>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((System.Uri address, CancellationToken _) => allowed.Contains(address.ToString())
                ? GenericResult.Success()
                : GenericResult.Failure(
                    ServicesResultCodes.ByName("OutboundAddressNotAllowed"),
                    ResultDetails.Create("address", address.Host, "setting", "AllowedOutboundAddresses")));
        return policy;
    }

    private static Mock<IRecipientDomainPolicy> Domains(params string[] allowed)
    {
        var policy = new Mock<IRecipientDomainPolicy>(MockBehavior.Strict);
        policy
            .Setup(p => p.Check(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string recipient, CancellationToken _) => allowed.Contains(recipient[(recipient.LastIndexOf('@') + 1)..])
                ? GenericResult.Success()
                : GenericResult.Failure(
                    ServicesResultCodes.ByName("RecipientDomainNotAllowed"),
                    ResultDetails.Create("domain", recipient[(recipient.LastIndexOf('@') + 1)..], "setting", "AllowedRecipientDomains")));
        return policy;
    }

    private static IEscalationPolicy Policy(bool enabled, params (string Recipient, string Type)[] recipients)
    {
        var level = new Mock<IEscalationLevel>();
        level.SetupGet(l => l.Recipients).Returns(recipients.Select(r =>
        {
            var recipient = new Mock<IEscalationRecipient>();
            recipient.SetupGet(x => x.Recipient).Returns(r.Recipient);
            recipient.SetupGet(x => x.RecipientType).Returns(r.Type);
            return recipient.Object;
        }).ToList());
        var policy = new Mock<IEscalationPolicy>();
        policy.SetupGet(p => p.IsEnabled).Returns(enabled);
        policy.SetupGet(p => p.Levels).Returns(new List<IEscalationLevel> { level.Object });
        return policy.Object;
    }

    private static Task<IGenericResult> Admit(IEscalationPolicy policy, IOutboundAddressPolicy addresses, IRecipientDomainPolicy domains)
        => EscalationRecipientAdmission.Admit(policy, addresses, domains, NullLogger.Instance, TestContext.Current.CancellationToken);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Operations.FDW9245")]
    public async Task AnEmailRecipientAtAnAllowedDomainIsAdmitted()
    {
        var result = await Admit(Policy(true, ("oncall@example.com", "Email")), Addresses().Object, Domains("example.com").Object);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Operations.FDW9245")]
    public async Task AnEmailRecipientAtADomainThatIsNotAllowedIsRefusedWithTheCodeForIt()
    {
        var result = await Admit(Policy(true, ("oncall@attacker.test", "Email")), Addresses().Object, Domains("example.com").Object);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => message.Code == "SERVICES-20193");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Operations.FDW9245")]
    public async Task AWebhookRecipientIsJudgedByItsAddressAndNeverByItsDomain()
    {
        var allowed = await Admit(Policy(true, ("https://hooks.example.com/services/T1", "Webhook")), Addresses("https://hooks.example.com/services/T1").Object, Domains().Object);
        var refused = await Admit(Policy(true, ("http://10.20.30.40:8080/api", "Webhook")), Addresses().Object, Domains().Object);

        allowed.IsSuccess.ShouldBeTrue();
        refused.IsFailure.ShouldBeTrue();
        refused.Messages.ShouldContain(message => message.Code == "SERVICES-20190");
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Operations.FDW9245")]
    [InlineData("not an address")]
    [InlineData("/relative/path")]
    [InlineData("ftp://files.example.com/x")]
    [InlineData("file:///etc/passwd")]
    public async Task AWebhookRecipientThatIsNotAnAbsoluteHttpAddressIsRefusedWithoutAskingTheList(string recipient)
    {
        var result = await Admit(Policy(true, (recipient, "Webhook")), new Mock<IOutboundAddressPolicy>(MockBehavior.Strict).Object, Domains().Object);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => message.Code == "OPS-40190");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Operations.FDW9245")]
    public async Task AnIntegrationKeyIsNotAnAddressAndAsksNeitherList()
    {
        var result = await Admit(
            Policy(true, ("0123456789abcdef", "IntegrationKey")),
            new Mock<IOutboundAddressPolicy>(MockBehavior.Strict).Object,
            new Mock<IRecipientDomainPolicy>(MockBehavior.Strict).Object);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Operations.FDW9245")]
    public async Task ARecipientOfATypeNoOneHoldsIsRefusedAndNeverSentTo()
    {
        var result = await Admit(
            Policy(true, ("oncall@example.com", "Carrier pigeon")),
            new Mock<IOutboundAddressPolicy>(MockBehavior.Strict).Object,
            new Mock<IRecipientDomainPolicy>(MockBehavior.Strict).Object);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => message.Code == "OPS-40191");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Operations.FDW9245")]
    public async Task OneRecipientNotAllowedRefusesAPolicyThatAlsoHoldsAnAllowedOne()
    {
        var result = await Admit(
            Policy(true, ("oncall@example.com", "Email"), ("oncall@attacker.test", "Email")), Addresses().Object, Domains("example.com").Object);

        result.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Operations.FDW9245")]
    public async Task ADisabledPolicyIsNotJudgedBecauseItSendsNothing()
    {
        var result = await Admit(
            Policy(false, ("oncall@attacker.test", "Email")),
            new Mock<IOutboundAddressPolicy>(MockBehavior.Strict).Object,
            new Mock<IRecipientDomainPolicy>(MockBehavior.Strict).Object);

        result.IsSuccess.ShouldBeTrue();
    }
}
