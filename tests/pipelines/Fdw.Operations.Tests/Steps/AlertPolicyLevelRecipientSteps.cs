using System.Collections.Generic;
using System.Linq;
using Fdw.Operations.Abstractions.Escalation;
using Fdw.Operations.Escalation;
using Fdw.Operations.Policies;
using Reqnroll;
using Xunit;

namespace Fdw.Operations.Tests.Steps;

/// <summary>The steps of AlertPolicyLevelRecipients.feature (FDW-4891, FDW-9493): a stored level of an Alert policy read back through <see cref="EscalationLevelRecord"/>.</summary>
[Binding]
internal sealed class AlertPolicyLevelRecipientSteps
{
    private AlertPolicyLevelConfiguration? _stored;
    private IReadOnlyList<IEscalationRecipient> _read = [];

    private static AlertPolicyLevelConfiguration Level(IEnumerable<(string Recipient, string Type)> recipients) => new()
    {
        Level = 1,
        Name = "First page",
        NotificationChannel = "Console",
        Severity = "Error",
        Recipients = [.. recipients.Select(r => new AlertPolicyLevelRecipientConfiguration { Name = r.Recipient, Recipient = r.Recipient, RecipientType = r.Type })],
    };

    private static IEnumerable<(string Recipient, string Type)> Rows(DataTable table) => table.Rows.Select(row => (row["recipient"], row["type"]));

    [Given("a stored level with no recipients")]
    public void AStoredLevelWithNoRecipients() => _stored = Level([]);

    [Given("a stored level with the recipients:")]
    public void AStoredLevelWithTheRecipients(DataTable recipients) => _stored = Level(Rows(recipients));

    [When("the level is read back")]
    public void TheLevelIsReadBack() => _read = new EscalationLevelRecord(Assert.IsType<AlertPolicyLevelConfiguration>(_stored)).Recipients;

    [Then("it has no recipients")]
    public void ItHasNoRecipients() => Assert.Empty(_read);

    [Then("its recipients are, in order:")]
    public void ItsRecipientsAre(DataTable recipients) => Assert.Equal(Rows(recipients), _read.Select(r => (r.Recipient, r.RecipientType)));
}
