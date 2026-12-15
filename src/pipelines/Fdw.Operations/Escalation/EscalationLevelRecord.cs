using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Operations.Abstractions.Escalation;
using Fdw.Operations.Policies;

namespace Fdw.Operations.Escalation;

/// <summary>
/// Internal adapter mapping <see cref="AlertPolicyLevelConfiguration"/> to <see cref="IEscalationLevel"/>.
/// </summary>
[ExcludeFromCodeCoverage]
internal sealed class EscalationLevelRecord : IEscalationLevel
{
    private readonly AlertPolicyLevelConfiguration _config;

    internal EscalationLevelRecord(AlertPolicyLevelConfiguration config)
    {
        _config = config;
    }

    public int Level => _config.Level;
    public string Name => _config.Name;
    public int DelayMinutes => _config.DelayMinutes;
    public string NotificationChannel => _config.NotificationChannel;
    public IReadOnlyList<IEscalationRecipient> Recipients => (_config.Recipients ?? []).Select(r => (IEscalationRecipient)new EscalationRecipientRecord(r)).ToList();
    public string? MessageTemplate => _config.Template;
    public string Severity => _config.Severity;
}
