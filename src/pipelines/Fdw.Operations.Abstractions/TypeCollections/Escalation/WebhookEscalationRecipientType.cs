using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Results;
using Fdw.Results;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.TypeCollections.Escalation;

/// <summary>
/// Webhook: The recipient is a webhook URL
/// </summary>
[TypeOption(typeof(EscalationRecipientTypes), "Webhook", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WebhookEscalationRecipientType : EscalationRecipientTypeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="WebhookEscalationRecipientType"/> class.
    /// </summary>
    public WebhookEscalationRecipientType()
        : base(name: "Webhook", description: "The recipient is a webhook URL")
    {
    }

    /// <inheritdoc/>
    /// <remarks>The recipient must be an absolute http or https address the platform administrator lists in <c>AllowedOutboundAddresses</c>.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result> Admit(string recipient, IOutboundAddressPolicy addresses, IRecipientDomainPolicy domains, ILogger logger, CancellationToken cancellationToken = default)
        => Uri.TryCreate(recipient, UriKind.Absolute, out var address)
           && (string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) || string.Equals(address.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
            ? addresses.Check(address, cancellationToken)
            : Task.FromResult<Result>(Failure.From(OperationsResultCodes.ByName("EscalationRecipientAddressInvalid"), logger));
}
