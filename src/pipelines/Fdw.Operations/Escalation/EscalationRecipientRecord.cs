using System.Diagnostics.CodeAnalysis;
using Fdw.Operations.Abstractions.Escalation;
using Fdw.Operations.Policies;

namespace Fdw.Operations.Escalation;

/// <summary>
/// Internal adapter mapping <see cref="AlertPolicyLevelRecipientConfiguration"/> to <see cref="IEscalationRecipient"/>.
/// </summary>
[ExcludeFromCodeCoverage]
internal sealed class EscalationRecipientRecord : IEscalationRecipient
{
    private readonly AlertPolicyLevelRecipientConfiguration _config;

    internal EscalationRecipientRecord(AlertPolicyLevelRecipientConfiguration config)
    {
        _config = config;
    }

    public string Recipient => _config.Recipient;

    public string RecipientType => _config.RecipientType;
}
