using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.TypeCollections.Escalation;

/// <summary>
/// Email: The recipient is an email address
/// </summary>
[TypeOption(typeof(EscalationRecipientTypes), "Email", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class EmailEscalationRecipientType : EscalationRecipientTypeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EmailEscalationRecipientType"/> class.
    /// </summary>
    public EmailEscalationRecipientType()
        : base(name: "Email", description: "The recipient is an email address")
    {
    }

    /// <inheritdoc/>
    /// <remarks>The recipient's domain must be one the platform administrator lists in <c>AllowedRecipientDomains</c>.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result> Admit(string recipient, IOutboundAddressPolicy addresses, IRecipientDomainPolicy domains, ILogger logger, CancellationToken cancellationToken = default)
        => domains.Check(recipient, cancellationToken);
}
