using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Results;
using Fdw.Results;
using Fdw.Services.Outbound;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Abstractions.TypeCollections.Escalation;

/// <summary>
/// Base class for escalation recipient types using the CRTP pattern: Email, Webhook or IntegrationKey.
/// </summary>
[ExcludeFromCodeCoverage]
public abstract class EscalationRecipientTypeBase : TypeOptionBase<EscalationRecipientTypeBase>, IEscalationRecipientType
{
    /// <summary>
    /// Initializes a new instance for the Empty sentinel.
    /// </summary>
    protected EscalationRecipientTypeBase()
        : base(0, "NotFound", "TypeOptions:NotFound", "Not Found", "Unknown escalation recipient type", null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EscalationRecipientTypeBase"/> class.
    /// </summary>
    /// <param name="name">Name of the option (must match the TypeOption attribute).</param>
    /// <param name="description">What choosing the option means.</param>
    protected EscalationRecipientTypeBase(string name, string description)
        : base(name, $"TypeOptions:{name}", name, description, null)
    {
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Every type states how its recipient is judged by overriding this. One that does not (the unknown type the collection answers for a name it
    /// does not hold included) refuses, so a recipient no type can judge is never sent to (FDW-9245). Not abstract because the collection's
    /// generated unknown type would otherwise be given a stub that answers nothing.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result> Admit(string recipient, IOutboundAddressPolicy addresses, IRecipientDomainPolicy domains, ILogger logger, CancellationToken cancellationToken = default)
        => Task.FromResult<Result>(Failure.From(
            OperationsResultCodes.ByName("EscalationRecipientTypeNotAdmitted"), logger, ResultDetails.Create("type", Name)));
}
