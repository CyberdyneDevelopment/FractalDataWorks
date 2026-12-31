using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Escalation;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.Results;
using Fdw.Operations.Policies;
using Fdw.Operations.Validators;
using Fdw.Results;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The steps of Policies.feature (FDW-9493): each policy type built over services that record what they were asked, fired on a run of a pipeline, and each type's
/// configuration checked by its validator.
/// </summary>
[Binding]
internal sealed class PolicySteps
{
    private static readonly Guid RunTenant = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly DateTimeOffset Fired = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private readonly CapturingLogger _logger = new();
    private readonly List<string> _asked = [];
    private readonly Dictionary<string, Guid> _rules = new(StringComparer.Ordinal);
    private readonly Mock<IEscalationAlerts> _alerts = new();
    private readonly Mock<IRunStopper> _stopper = new();
    private readonly Mock<IPipelineDisabler> _pipelines = new();
    private readonly Mock<IConnectionDisabler> _connections = new();
    private readonly Mock<IEvaluationNotifier> _notifier = new();
    private readonly Mock<ISchedulePauser> _pauser = new();
    private readonly Mock<IPolicyHolds> _holds = new();
    private readonly Dictionary<string, Func<IPolicy<IEvaluationSubject>>> _builders;
    private readonly Dictionary<string, Func<IReadOnlyList<string>>> _validators;
    private bool _servicesMissing;
    private string _type = string.Empty;
    private string _kind = string.Empty;
    private int? _minutes;
    private List<NotifyPolicyRuleConfiguration> _notifyRules = [];
    private IReadOnlyList<Guid> _notified = [];
    private PolicyHoldRequest? _hold;
    private Result? _acted;
    private IReadOnlyList<string> _refusals = [];

    public PolicySteps()
    {
        _alerts.Setup(alerts => alerts.Open(It.IsAny<EscalationAlertRequest>(), It.IsAny<CancellationToken>()))
            .Callback(() => _asked.Add("the alerts"))
            .ReturnsAsync(Result<EscalationOpened>.Succeeded(new EscalationOpened(EscalationOpenOutcomes.ByName("Opened"), null)));
        _stopper.Setup(stopper => stopper.Stop(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback(() => _asked.Add("the run stopper")).ReturnsAsync(Result.Succeeded());
        _pipelines.Setup(disabler => disabler.Disable(It.IsAny<PolicyFiring<IEvaluationSubject>>(), It.IsAny<CancellationToken>()))
            .Callback(() => _asked.Add("the pipeline disabler")).ReturnsAsync(Result.Succeeded());
        _connections.Setup(disabler => disabler.Disable(It.IsAny<PolicyFiring<IEvaluationSubject>>(), It.IsAny<CancellationToken>()))
            .Callback(() => _asked.Add("the connection disabler")).ReturnsAsync(Result.Succeeded());
        _notifier.Setup(notifier => notifier.Notify(
                RunTenant, It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyDictionary<string, object?>>(), It.IsAny<CancellationToken>()))
            .Callback((Guid _, IReadOnlyList<Guid> rules, string _, string _, IReadOnlyDictionary<string, object?> _, CancellationToken _) =>
            {
                _asked.Add("the notifier");
                _notified = rules;
            })
            .ReturnsAsync(Result.Succeeded());
        _pauser.Setup(pauser => pauser.Pause(It.IsAny<PolicyFiring<IEvaluationSubject>>(), It.IsAny<CancellationToken>()))
            .Callback(() => _asked.Add("the schedule pauser")).ReturnsAsync(Result.Succeeded());
        _holds.Setup(holds => holds.Open(It.IsAny<PolicyHoldRequest>(), It.IsAny<CancellationToken>()))
            .Callback((PolicyHoldRequest request, CancellationToken _) =>
            {
                _asked.Add("the holds");
                _hold = request;
            })
            .ReturnsAsync((PolicyHoldRequest request, CancellationToken _) => Result<PolicyHold>.Succeeded(new PolicyHold(
                Guid.NewGuid(), request.TenantId, request.PolicyId, request.SubjectKind, request.SubjectId, request.EvaluationName, request.HeldFrom, request.HeldUntil,
                null, null, request.OpenedBy)));

        _builders = new(StringComparer.Ordinal)
        {
            ["Alert"] = () => new AlertPolicy(new AlertPolicyConfiguration { Id = Guid.NewGuid(), Name = "page-the-team", Implementation = "Alert" }, Seam(_alerts), _logger),
            ["StopRun"] = () => new StopRunPolicy(new StopRunPolicyConfiguration { Id = Guid.NewGuid(), Name = "stop", Implementation = "StopRun" }, Seam(_stopper), _logger),
            ["DisablePipeline"] = () => new DisablePipelinePolicy(
                new DisablePipelinePolicyConfiguration { Id = Guid.NewGuid(), Name = "off", Implementation = "DisablePipeline" }, Seam(_pipelines), _logger),
            ["DisableConnection"] = () => new DisableConnectionPolicy(
                new DisableConnectionPolicyConfiguration { Id = Guid.NewGuid(), Name = "off", Implementation = "DisableConnection" }, Seam(_connections), _logger),
            ["Notify"] = () => new NotifyPolicy(Notify(), Seam(_notifier), _logger),
            ["PauseSchedule"] = () => new PauseSchedulePolicy(Pause(), Seam(_pauser), Seam(_holds), _logger),
            ["HoldNewRuns"] = () => new HoldNewRunsPolicy(Hold(), Seam(_holds), _logger),
            ["Continue"] = () => new ContinuePolicy(new ContinuePolicyConfiguration { Id = Guid.NewGuid(), Name = "go-on", Implementation = "Continue" }, _logger),
        };

        _validators = new(StringComparer.Ordinal)
        {
            ["Notify"] = () => [.. new NotifyPolicyConfigurationValidator().Validate(Notify()).Errors.Select(error => error.ErrorMessage)],
            ["PauseSchedule"] = () => [.. new PauseSchedulePolicyConfigurationValidator().Validate(Pause()).Errors.Select(error => error.ErrorMessage)],
            ["HoldNewRuns"] = () => [.. new HoldNewRunsPolicyConfigurationValidator().Validate(Hold()).Errors.Select(error => error.ErrorMessage)],
        };
    }

    private T? Seam<T>(Mock<T> seam)
        where T : class
        => _servicesMissing ? null : seam.Object;

    private NotifyPolicyConfiguration Notify() =>
        new() { Id = Guid.NewGuid(), Name = "tell-them", Implementation = "Notify", Rules = _notifyRules };

    private PauseSchedulePolicyConfiguration Pause() =>
        new() { Id = Guid.NewGuid(), Name = "pause", Implementation = "PauseSchedule", PauseKind = _kind, PauseMinutes = _minutes };

    private HoldNewRunsPolicyConfiguration Hold() =>
        new() { Id = Guid.NewGuid(), Name = "hold", Implementation = "HoldNewRuns", HoldKind = _kind, HoldMinutes = _minutes };

    private PolicyHoldRequest HoldOpened() => Assert.IsType<PolicyHoldRequest>(_hold);

    [Given("a host without the policies' services")]
    public void AHostWithoutTheServices() => _servicesMissing = true;

    [Given("a {string} policy")]
    public void APolicy(string type)
    {
        Assert.True(_builders.ContainsKey(type), $"The scenario states the policy type '{type}', which these steps do not build.");
        _type = type;
    }

    [Given("a {string} policy of the kind {string}")]
    public void APolicyOfTheKind(string type, string kind)
    {
        APolicy(type);
        _kind = kind;
    }

    [Given("a {string} policy whose rules are stored as:")]
    public void APolicyWhoseRulesAre(string type, DataTable rules)
    {
        APolicy(type);
        _notifyRules = [.. rules.Rows.Select(row => new NotifyPolicyRuleConfiguration
        {
            Id = Guid.NewGuid(),
            NotificationRuleId = _rules[row["rule"]] = Guid.NewGuid(),
            Ordinal = int.Parse(row["ordinal"], System.Globalization.CultureInfo.InvariantCulture),
        })];
    }

    [Given("it states {int} minutes")]
    public void ItStatesMinutes(int minutes) => _minutes = minutes;

    [When("a rule fires it on a run of the pipeline {string}")]
    public async Task ARuleFiresIt(string pipeline) =>
        _acted = await _builders[_type]().Act(
            new PolicyFiring<IEvaluationSubject>(
                new PipelineRun(Guid.NewGuid(), pipeline, RunTenant, Guid.NewGuid(), Fired, "Failed", null, null, null, null, null, null, null, null, string.Empty), "runs-too-slow", 1,
                new Dictionary<string, object?>(StringComparer.Ordinal), "runMinutes >= 30"),
            TestContext.Current.CancellationToken);

    [When("its configuration is checked")]
    public void ItsConfigurationIsChecked() => _refusals = _validators[_type]();

    [Then("it acts, asking only {string}")]
    public void ItActsAskingOnly(string service)
    {
        var acted = Assert.IsAssignableFrom<Result>(_acted);
        Assert.True(acted.IsSuccess, acted.CurrentMessage);
        Assert.Equal(new[] { service }, _asked);
    }

    [Then("it acts, asking nothing")]
    public void ItActsAskingNothing()
    {
        var acted = Assert.IsAssignableFrom<Result>(_acted);
        Assert.True(acted.IsSuccess, acted.CurrentMessage);
        Assert.Empty(_asked);
    }

    [Then("it is refused with {string}, asking nothing")]
    public void ItIsRefusedWith(string code)
    {
        var acted = Assert.IsAssignableFrom<Result>(_acted);
        Assert.True(acted.IsFailure);
        Assert.Contains(_logger.Entries, entry => string.Equals(entry.Event.Name, OperationsResultCodes.ByName(code).Code, StringComparison.Ordinal));
        Assert.Empty(_asked);
    }

    [Then("the notifier is asked for the rules {string} then {string}")]
    public void TheNotifierIsAskedFor(string first, string second) => Assert.Equal(new[] { _rules[first], _rules[second] }, _notified);

    [Then("the hold runs from the time the rule fired until {int} minutes later")]
    public void TheHoldRunsUntil(int minutes)
    {
        Assert.Equal(Fired, HoldOpened().HeldFrom);
        Assert.Equal(Fired.AddMinutes(minutes), HoldOpened().HeldUntil);
    }

    [Then("the hold runs from the time the rule fired with no end")]
    public void TheHoldRunsWithNoEnd()
    {
        Assert.Equal(Fired, HoldOpened().HeldFrom);
        Assert.Null(HoldOpened().HeldUntil);
    }

    [Then("it is refused, saying {string}")]
    public void ItIsRefusedSaying(string words) => Assert.Contains(_refusals, refusal => refusal.Contains(words, StringComparison.Ordinal));

    [Then("a {string} policy acts {string}, and {word} act on a {string}")]
    public static void APolicyTypeActsAt(string type, string moment, string can, string subject)
    {
        Assert.Equal(moment, PolicyTypes.ByName(type).ActsAt.Name);
        Assert.Equal(string.Equals(can, "can", StringComparison.Ordinal), PolicyTypes.ByName(type).CanActOn(EvaluationSubjectKinds.ByName(subject)));
    }
}
