using Fdw.Messages;
using Fdw.Operations.Abstractions.Escalation;
using Fdw.Operations.Data;
using Fdw.Operations.Escalation;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Settings;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The steps of EscalationAlerts.feature (FDW-3863, FDW-8238, FDW-9493): the real alerts over a store in memory, a clock a scenario moves, and the Alert policies a scenario
/// states, each known by its Id.
/// </summary>
[Binding]
internal sealed class EscalationAlertSteps
{
    private static readonly Guid Tenant = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset Start = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);
    private static readonly Dictionary<string, Guid> PolicyIds = new(StringComparer.Ordinal)
    {
        ["Ops"] = Guid.Parse("0b5e0000-0000-4000-8000-000000000001"),
        ["Nobody"] = Guid.Parse("0b5e0000-0000-4000-8000-000000000002"),
    };

    private static readonly Dictionary<string, Guid> Tenants = new(StringComparer.Ordinal)
    {
        ["our tenant"] = Tenant,
        ["another tenant"] = Guid.Parse("11111111-1111-1111-1111-111111111112"),
        ["the global tenant"] = Guid.Parse("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF"),
        ["the system tenant"] = Guid.Parse("DDDDDDDD-DDDD-DDDD-DDDD-DDDDDDDDDDDD"),
    };

    private readonly MemoryStore _store = new();
    private readonly Clock _clock = new(Start);
    private readonly Mock<IEscalationService> _policies = new();
    private readonly Mock<INotificationServiceProvider> _notifications = new();
    private readonly Dictionary<string, Mock<INotificationService>> _channels = new(StringComparer.Ordinal);
    private readonly Mock<IAuthenticationContextAccessor> _auth = new();
    private readonly Mock<ICacheChangeObserver> _changes = new();
    private readonly List<IEscalationPolicy> _listed = [];
    private readonly Dictionary<string, EscalationAlertRow> _rows = new(StringComparer.Ordinal);
    private string? _priority;
    private EscalationAlerts? _alerts;
    private EscalationAlert? _first;
    private Result<EscalationOpened>? _opened;
    private Result<EscalationAlert>? _changed;
    private Result<IReadOnlyList<EscalationAlert>>? _list;
    private Result<int>? _advanced;

    public EscalationAlertSteps()
    {
        _policies.Setup(p => p.GetAllPolicies(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<IReadOnlyList<IEscalationPolicy>>.Succeeded([.. _listed]));
        _policies.Setup(p => p.GetEnabledPolicies(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<IReadOnlyList<IEscalationPolicy>>.Succeeded([.. _listed.Where(policy => policy.IsEnabled)]));
        _changes.Setup(c => c.Observe(It.IsAny<CancellationToken>())).ReturnsAsync(Result<IReadOnlyList<string>>.Succeeded([]));
        _policies.Setup(p => p.TenantOf(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(Tenant));
        _notifications.Setup(n => n.GetInTenant(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("the tenant has no such channel")));
        var context = new Mock<IAuthenticationContext>();
        context.SetupGet(c => c.IsSystemContext).Returns(false);
        context.SetupGet(c => c.ActiveTenantId).Returns(Tenant);
        context.SetupGet(c => c.Claims).Returns(new Dictionary<string, object>(StringComparer.Ordinal));
        _auth.SetupGet(a => a.Current).Returns(context.Object);
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class MemoryStore : IEscalationAlertStore
    {
        public List<EscalationAlertRow> Rows { get; } = [];

        public Task<Result> Add(EscalationAlertRow alert, CancellationToken cancellationToken = default)
        {
            Rows.Add(alert);
            return Task.FromResult(Result.Succeeded());
        }

        public Task<Result> Update(EscalationAlertRow alert, IReadOnlyList<string> sets, CancellationToken cancellationToken = default) => Task.FromResult(Result.Succeeded());

        public Task<Result<EscalationAlertRow?>> Find(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result<EscalationAlertRow?>.Succeeded(Rows.FirstOrDefault(row => row.Id == id)));

        public Task<Result<IReadOnlyList<EscalationAlertRow>>> OfEvaluation(
            Guid tenantId, string subjectKind, string subjectName, string evaluationName, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result<IReadOnlyList<EscalationAlertRow>>.Succeeded([.. Rows.Where(row =>
                row.TenantId == tenantId
                && string.Equals(row.SubjectKind, subjectKind, StringComparison.Ordinal)
                && string.Equals(row.SubjectName, subjectName, StringComparison.Ordinal)
                && string.Equals(row.EvaluationName, evaluationName, StringComparison.Ordinal))]));

        public Task<Result<IReadOnlyList<EscalationAlertRow>>> List(string? state, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result<IReadOnlyList<EscalationAlertRow>>.Succeeded([.. Rows.Where(row => state is null || string.Equals(row.State, state, StringComparison.Ordinal))]));
    }

    private sealed class TestRecipient(string recipient, string recipientType) : IEscalationRecipient
    {
        public string Recipient { get; } = recipient;

        public string RecipientType { get; } = recipientType;
    }

    private sealed class TestLevel(int level, int delayMinutes) : IEscalationLevel
    {
        public int Level { get; } = level;

        public string Name => "Level";

        public int DelayMinutes { get; } = delayMinutes;

        public string NotificationChannel => "OpsMail";

        public IReadOnlyList<IEscalationRecipient> Recipients => [new TestRecipient("ops@example.test", "Email")];

        public string? MessageTemplate => null;

        public string Severity => "Warning";
    }

    private sealed class TestPolicy(Guid id, string name, bool enabled, int cooldownMinutes, params IEscalationLevel[] levels) : IEscalationPolicy
    {
        public Guid Id { get; } = id;

        public string Name { get; } = name;

        public bool IsEnabled { get; } = enabled;

        public Guid? WorkflowId => null;

        public Guid? ScheduleId => null;

        public int MaxEscalationLevel => 2;

        public int CooldownMinutes { get; } = cooldownMinutes;

        public int MaxRetries => 0;

        public int RetryDelaySeconds => 0;

        public IReadOnlyList<IEscalationLevel> Levels { get; } = levels;
    }

    private sealed class Settings(string? priority) : IEffectiveSettingsProvider
    {
        public Task<Result<StatedSetting<T>>> Read<T>(string settingName, Guid? tenantId = null, string? roleName = null, CancellationToken cancellationToken = default)
            => Task.FromResult(TryGetEffectiveValue<T>(settingName, out var value, tenantId, roleName)
                ? Result<StatedSetting<T>>.Succeeded(StatedSetting<T>.Of(value))
                : Result<StatedSetting<T>>.Succeeded(StatedSetting<T>.Nothing));

        public bool TryGetEffectiveValue<T>(string settingName, out T value, Guid? tenantId = null, string? roleName = null)
        {
            if (priority is not null && string.Equals(settingName, SettingDefinitions.EscalationNotificationPriority, StringComparison.Ordinal) && typeof(T) == typeof(string))
            {
                value = (T)(object)priority;
                return true;
            }

            value = default!;
            return false;
        }
    }

    private EscalationAlerts Alerts()
    {
        _alerts ??= new EscalationAlerts(
            _store, _policies.Object, _notifications.Object, new Settings(_priority), _auth.Object, new ExecutionReachStore().Scopes(_auth.Object),
            _changes.Object, _clock, NullLogger<EscalationAlerts>.Instance);
        return _alerts;
    }

    private static TestPolicy Policy(string name, bool enabled, int cooldownMinutes, bool withLevels) =>
        withLevels
            ? new TestPolicy(PolicyIds[name], name, enabled, cooldownMinutes, new TestLevel(1, 5), new TestLevel(2, 15))
            : new TestPolicy(PolicyIds[name], name, enabled, cooldownMinutes);

    private void Replace(string name, Func<IEscalationPolicy, TestPolicy> change)
    {
        var index = _listed.FindIndex(policy => policy.Id == PolicyIds[name]);
        _listed[index] = change(_listed[index]);
    }

    private void ListsInOrder(params Result<IReadOnlyList<IEscalationPolicy>>[] reads)
    {
        var sequence = _policies.SetupSequence(p => p.GetAllPolicies(It.IsAny<CancellationToken>()));
        foreach (var read in reads)
        {
            sequence = sequence.ReturnsAsync(read);
        }
    }

    private static Result<IReadOnlyList<IEscalationPolicy>> Listed(params IEscalationPolicy[] policies) => Result<IReadOnlyList<IEscalationPolicy>>.Succeeded(policies);

    private EscalationAlert Alert()
    {
        Assert.True(Assert.IsAssignableFrom<Result<EscalationOpened>>(_opened).HasSucceeded(out var openedValue));
        return Assert.IsType<EscalationAlert>(openedValue?.Alert);
    }

    [Given("the Alert policy {string} with two levels and a cooldown of {int} minutes")]
    public void TheAlertPolicy(string name, int cooldown) => _listed.Add(Policy(name, true, cooldown, withLevels: true));

    [Given("the policy {string} is as stated")]
    public void ThePolicyIsAsStated(string name) => Assert.Contains(_listed, policy => policy.Id == PolicyIds[name]);

    [Given("the policy {string} is switched off")]
    [When("the policy {string} is switched off")]
    public void ThePolicyIsSwitchedOff(string name) => Replace(name, policy => Policy(name, false, policy.CooldownMinutes, withLevels: policy.Levels.Count > 0));

    [Given("the policy {string} has no level")]
    public void ThePolicyHasNoLevel(string name) => Replace(name, policy => Policy(name, policy.IsEnabled, policy.CooldownMinutes, withLevels: false));

    [Given("the policy {string} belongs to {string}")]
    public void ThePolicyBelongsTo(string name, string tenant)
        => _policies.Setup(p => p.TenantOf(PolicyIds[name], It.IsAny<CancellationToken>())).ReturnsAsync(Result<Guid>.Succeeded(Tenants[tenant]));

    [Given("the tenant of the policy {string} cannot be read")]
    public void TheTenantOfThePolicyCannotBeRead(string name)
        => _policies.Setup(p => p.TenantOf(PolicyIds[name], It.IsAny<CancellationToken>())).ReturnsAsync(Failure.From(new GenericMessage("the store refused the query")));

    [Given("{string} has the channel of the levels")]
    public void HasTheChannelOfTheLevels(string tenant)
    {
        var channel = new Mock<INotificationService>();
        channel.SetupGet(c => c.ServiceType).Returns("Email");
        channel.Setup(c => c.Send(It.IsAny<INotificationRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<INotificationResult>.Succeeded(new Mock<INotificationResult>().Object));
        _channels[tenant] = channel;
        _notifications.Setup(n => n.GetInTenant("OpsMail", Tenants[tenant], It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPlatformNotification>.Succeeded(channel.Object));
    }

    [Given("the escalation priority setting is {string}")]
    public void ThePrioritySettingIs(string priority) => _priority = priority;

    [Given("this host's list lacks {string} and another host has written it")]
    public void AnotherHostWroteIt(string name)
    {
        ListsInOrder(Listed(), Listed([.. _listed.Where(policy => policy.Id == PolicyIds[name])]));
        _changes.Setup(c => c.Observe(It.IsAny<CancellationToken>())).ReturnsAsync(Result<IReadOnlyList<string>>.Succeeded(["workflow.Policy"]));
    }

    [Given("no host has written the policy {string}")]
    public void NoHostWroteIt(string name) => ListsInOrder(Listed(), Listed());

    [Given("the published changes cannot be read: {string}")]
    public void TheChangesCannotBeRead(string reason) =>
        _changes.Setup(c => c.Observe(It.IsAny<CancellationToken>())).ReturnsAsync(Failure.From(new GenericMessage(reason)));

    [Given("the second read of this host's list fails: {string}")]
    public void TheSecondReadFails(string reason) =>
        ListsInOrder(Listed(), Failure.From(new GenericMessage(reason)));

    [Given("an alert of {string} is firing")]
    public void AnAlertIsFiring(string tenant)
    {
        var row = new EscalationAlertRow
        {
            TenantId = Tenants[tenant], State = EscalationAlertStates.Firing, PolicyId = PolicyIds["Ops"], SubjectKind = "Pipeline", SubjectName = tenant, EvaluationName = "t",
        };
        _store.Rows.Add(row);
        _rows[tenant] = row;
    }

    [Given("a run of the global tenant is acting")]
    public void ARunOfTheGlobalTenantIsActing() =>
        _auth.SetupGet(a => a.Current).Returns(new TenantRunAuthenticationContext(Guid.NewGuid(), "Orders", Tenants["the global tenant"], ["etl-runner"], []));

    [Given("the platform is acting")]
    public void ThePlatformIsActing()
    {
        var platform = new Mock<IAuthenticationContext>();
        platform.SetupGet(c => c.ActiveTenantId).Returns(Tenant);
        platform.SetupGet(c => c.Claims).Returns(new Dictionary<string, object>(StringComparer.Ordinal) { ["globalTenant"] = "true" });
        _auth.SetupGet(a => a.Current).Returns(platform.Object);
    }

    [When("the evaluation {string} fires on the policy {string}")]
    public async Task TheEvaluationFires(string evaluation, string policy)
    {
        _opened = await Alerts().Open(
            new EscalationAlertRequest(Tenant, "Pipeline", "monthly-sales", evaluation, PolicyIds[policy], "monthly-sales keeps failing", "Last failures: ..."),
            TestContext.Current.CancellationToken);
        if (Assert.IsAssignableFrom<Result<EscalationOpened>>(_opened).HasSucceeded(out var openedValue))
            _first ??= openedValue?.Alert;
    }

    [When("{string} acknowledges the alert")]
    public async Task AcknowledgesTheAlert(string person) => _changed = await Alerts().Acknowledge(Assert.IsType<EscalationAlert>(_first).Id, person, TestContext.Current.CancellationToken);

    [When("{string} resolves the alert")]
    public async Task ResolvesTheAlert(string person) => _changed = await Alerts().Resolve(Assert.IsType<EscalationAlert>(_first).Id, person, TestContext.Current.CancellationToken);

    [When("{string} acknowledges the alert of {string}")]
    public async Task AcknowledgesTheAlertOf(string person, string tenant) =>
        _changed = await Alerts().Acknowledge(_rows[tenant].Id, person, TestContext.Current.CancellationToken);

    [When("it is {int} minutes after the start")]
    public void ItIsMinutesAfterTheStart(int minutes) => _clock.Now = Start.AddMinutes(minutes);

    [When("the alerts in the state {string} are listed")]
    public async Task TheAlertsInTheStateAreListed(string state) => _list = await Alerts().List(state, TestContext.Current.CancellationToken);

    [When("the alerts are listed")]
    public async Task TheAlertsAreListed() => _list = await Alerts().List(null, TestContext.Current.CancellationToken);

    [When("the alerts are advanced to {int} minutes after the start")]
    public async Task TheAlertsAreAdvanced(int minutes) => _advanced = await Alerts().Advance(Start.AddMinutes(minutes), TestContext.Current.CancellationToken);

    [Then("the answer is {string}")]
    public void TheAnswerIs(string outcome)
    {
        var opened = Assert.IsAssignableFrom<Result<EscalationOpened>>(_opened);
        Assert.True(opened.IsSuccess, opened.CurrentMessage);
        Assert.Equal(outcome, Assert.IsType<EscalationOpened>(opened.ShouldHaveSucceeded()).Outcome.Name);
    }

    [Then("the answer is {string}, with the first alert")]
    public void TheAnswerIsWithTheFirstAlert(string outcome)
    {
        TheAnswerIs(outcome);
        Assert.Equal(Assert.IsType<EscalationAlert>(_first).Id, Alert().Id);
    }

    [Then("the alert is firing at level {int} on the policy {string}, fired at the start")]
    public void TheAlertIsFiring(int level, string policy)
    {
        var alert = Alert();
        Assert.Equal(EscalationAlertStates.Firing, alert.State);
        Assert.Equal(level, alert.CurrentLevel);
        Assert.Equal(PolicyIds[policy], alert.PolicyId);
        Assert.Equal(Start, alert.FiredAt);
    }

    [Then("{int} alert(s) is/are stored")]
    public void AlertsAreStored(int count) => Assert.Equal(count, _store.Rows.Count);

    [Then("no alert is stored")]
    public void NoAlertIsStored() => Assert.Empty(_store.Rows);

    [Then("the open is refused with the code {string}")]
    public void TheOpenIsRefusedWithTheCode(string code)
    {
        var opened = Assert.IsAssignableFrom<Result<EscalationOpened>>(_opened);
        Assert.True(opened.IsFailure);
        Assert.Equal(code, opened.Messages[^1].Code);
    }

    [Then("the open is refused with the message {string}")]
    public void TheOpenIsRefusedWithTheMessage(string message)
    {
        var opened = Assert.IsAssignableFrom<Result<EscalationOpened>>(_opened);
        Assert.True(opened.IsFailure);
        Assert.Equal(message, opened.CurrentMessage);
    }

    [Then("the alert is {string} by {string}")]
    public void TheAlertIsAcknowledgedBy(string state, string person)
    {
        var changed = Assert.IsAssignableFrom<Result<EscalationAlert>>(_changed);
        Assert.True(changed.IsSuccess, changed.CurrentMessage);
        var alert = Assert.IsType<EscalationAlert>(changed.ShouldHaveSucceeded());
        Assert.Equal(state, alert.State);
        Assert.Equal(person, alert.AcknowledgedBy);
    }

    [Then("the alert is {string} at the start")]
    public void TheAlertIsResolvedAtTheStart(string state)
    {
        var changed = Assert.IsAssignableFrom<Result<EscalationAlert>>(_changed);
        Assert.True(changed.IsSuccess, changed.CurrentMessage);
        var alert = Assert.IsType<EscalationAlert>(changed.ShouldHaveSucceeded());
        Assert.Equal(state, alert.State);
        Assert.Equal(Start, alert.ResolvedAt);
    }

    [Then("that is refused")]
    public void ThatIsRefused() => Assert.True(Assert.IsAssignableFrom<Result<EscalationAlert>>(_changed).IsFailure);

    [Then("the list is refused")]
    public void TheListIsRefused() => Assert.True(Assert.IsAssignableFrom<Result<IReadOnlyList<EscalationAlert>>>(_list).IsFailure);

    [Then("no alert is listed")]
    public void NoAlertIsListed() => Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<EscalationAlert>>(Assert.IsAssignableFrom<Result<IReadOnlyList<EscalationAlert>>>(_list).ShouldHaveSucceeded()));

    [Then("the alerts listed are those of {string}")]
    public void TheAlertsListedAreThoseOf(string tenant) =>
        Assert.Equal(Tenants[tenant], Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<EscalationAlert>>(Assert.IsAssignableFrom<Result<IReadOnlyList<EscalationAlert>>>(_list).ShouldHaveSucceeded())).TenantId);

    [Then("the alert of {string} is still firing")]
    public void TheAlertIsStillFiring(string tenant) => Assert.Equal(EscalationAlertStates.Firing, _rows[tenant].State);

    [Then("the channel of {string} was sent {int} message(s)")]
    public void TheChannelWasSent(string tenant, int count)
        => _channels[tenant].Verify(c => c.Send(It.IsAny<INotificationRequest>(), It.IsAny<CancellationToken>()), Times.Exactly(count));

    [Then("{int} level(s) is/are sent")]
    public void LevelsAreSent(int count)
    {
        var advanced = Assert.IsAssignableFrom<Result<int>>(_advanced);
        Assert.True(advanced.IsSuccess, advanced.CurrentMessage);
        Assert.Equal(count, advanced.ShouldHaveSucceeded());
    }

    [Then("the alert is at level {int}")]
    public void TheAlertIsAtLevel(int level) => Assert.Equal(level, _store.Rows.Single(row => row.Id == Assert.IsType<EscalationAlert>(_first).Id).CurrentLevel);

    [Then("the enabled policies were read {int} time(s)")]
    public void TheEnabledPoliciesWereRead(int times) => _policies.Verify(p => p.GetEnabledPolicies(It.IsAny<CancellationToken>()), Times.Exactly(times));

    [Then("the published changes were looked at {int} time(s)")]
    public void TheChangesWereLookedAt(int times) => _changes.Verify(c => c.Observe(It.IsAny<CancellationToken>()), Times.Exactly(times));

    [Then("the list of policies was read {int} time(s)")]
    public void TheListWasRead(int times) => _policies.Verify(p => p.GetAllPolicies(It.IsAny<CancellationToken>()), Times.Exactly(times));
}
