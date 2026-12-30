using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.TypeCollections.Escalation;

/// <summary>
/// IntegrationKey: The recipient is the integration key of an incident service
/// </summary>
[TypeOption(typeof(EscalationRecipientTypes), "IntegrationKey", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class IntegrationKeyEscalationRecipientType : EscalationRecipientTypeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="IntegrationKeyEscalationRecipientType"/> class.
    /// </summary>
    public IntegrationKeyEscalationRecipientType()
        : base(name: "IntegrationKey", description: "The recipient is the integration key of an incident service")
    {
    }

    /// <inheritdoc/>
    /// <remarks>A key that names an incident service is not an address: no address or domain is stated, so there is nothing to judge here (FDW-9245).</remarks>
    [ReturnsResultCodes]
    public override Task<Result> Admit(string recipient, IOutboundAddressPolicy addresses, IRecipientDomainPolicy domains, ILogger logger, CancellationToken cancellationToken = default)
        => Task.FromResult<Result>(Result.Succeeded());
}
