using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Configuration;
using Fdw.Operations.Evaluations;
using Fdw.Operations.Evaluations.Dates;
using Fdw.Operations.Evaluations.ExecutionMonitor;
using Fdw.Operations.Evaluations.HclLcl;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The steps of ExecutionMonitorEvaluations.feature (FDW-9502): each configuration is read from JSON by the real type, checked by its Check, built by its real factory,
/// and the evaluator measures a <see cref="PipelineWatch"/> or <see cref="ScheduleWatch"/> against executions held in memory behind the executions contract.
/// </summary>
[Binding]
internal sealed class ExecutionMonitorEvaluationSteps
{
    private const string Evaluation = "Nightly load in time";
    private const int DeclaredSeconds = 60;

    private static readonly DateTimeOffset At = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private readonly Mock<IServiceProvider> _services = new();
    private readonly Mock<IExecutionTracker> _executions = new();
    private readonly Mock<IEvaluationConfigurationProvider> _evaluations = new();
    private readonly List<IExecutionItem> _running = [];
    private readonly List<IExecutionItem> _ended = [];
    private readonly Guid _subjectId = Guid.NewGuid();
    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly Guid _windowId = Guid.Parse("0193e5a0-0000-7000-8000-000000009502");
    private IEvaluationImplementationConfiguration? _window;
    private string _json = string.Empty;
    private DateTimeOffset? _due;
    private Guid? _overran;
    private Measurement? _measured;
    private Result? _refused;
    private ExecutionMonitorSettings? _registered;

    /// <summary>Initializes a new instance of the <see cref="ExecutionMonitorEvaluationSteps"/> class.</summary>
    public ExecutionMonitorEvaluationSteps()
    {
        _services.Setup(services => services.GetService(typeof(IEvaluationConfigurationProvider))).Returns(() => _evaluations.Object);
        _evaluations.Setup(provider => provider.Get(_windowId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _window is null ? Result<IEvaluationImplementationConfiguration>.NoValue() : Result<IEvaluationImplementationConfiguration>.Succeeded(_window));
        _executions.Setup(tracker => tracker.Running(It.IsAny<IExecutionItemType>(), _subjectId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<IReadOnlyList<IExecutionItem>>.Succeeded([.. _running]));
        _executions.Setup(tracker => tracker.Last(It.IsAny<IExecutionItemType>(), _subjectId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<ExecutionItemFound>.Succeeded(new ExecutionItemFound([.. _running.Concat(_ended).OrderByDescending(item => item.CreatedAt).Take(1)])));
        _executions.Setup(tracker => tracker.NewestEnded(It.IsAny<IExecutionItemType>(), _subjectId, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IExecutionItemType _, Guid _, int count, CancellationToken _) =>
                Result<IReadOnlyList<IExecutionItem>>.Succeeded([.. _ended.OrderByDescending(item => item.CompletedAt).Take(count)]));
        _executions.Setup(tracker => tracker.EndedBetween(It.IsAny<IExecutionItemType>(), _subjectId, It.IsAny<DateTimeOffset>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IExecutionItemType _, Guid? _, DateTimeOffset from, DateTimeOffset to, CancellationToken _) =>
                Result<IReadOnlyList<IExecutionItem>>.Succeeded([.. _ended.Where(item => item.CompletedAt >= from && item.CompletedAt <= to)]));
    }

    private static IEvaluationType Type
    {
        get
        {
            var type = EvaluationTypes.ByName("ExecutionMonitor");
            Assert.NotSame(EvaluationTypes.NotFound, type);
            return type;
        }
    }

    private static ExecutionMonitorEvaluationType Monitor => Assert.IsType<ExecutionMonitorEvaluationType>(Type);

    private static IExecutionItem Item(DateTimeOffset createdAt, DateTimeOffset? startedAt, DateTimeOffset? completedAt, DateTimeOffset? dueAt)
    {
        var item = new Mock<IExecutionItem>();
        var id = Guid.NewGuid();
        item.Setup(execution => execution.Id).Returns(id);
        item.Setup(execution => execution.CreatedAt).Returns(createdAt);
        item.Setup(execution => execution.StartedAt).Returns(startedAt);
        item.Setup(execution => execution.CompletedAt).Returns(completedAt);
        item.Setup(execution => execution.DueAt).Returns(dueAt);
        return item.Object;
    }

    [Given(@"^the ExecutionMonitor configuration (\{.+\})$")]
    public void TheConfiguration(string json) => _json = json.Trim();

    [Given(@"^the ExecutionMonitor configuration watches that window with (\{.+\})$")]
    public void TheConfigurationWatchesTheWindow(string json)
    {
        using var document = JsonDocument.Parse(json);
        var members = document.RootElement.EnumerateObject().ToDictionary(member => member.Name, member => (object)member.Value, StringComparer.Ordinal);
        members["windowEvaluationId"] = _windowId;
        _json = JsonSerializer.Serialize(members);
    }

    [Given("a run of the pipeline started {int} seconds ago and has not ended")]
    public void ARunStarted(int seconds)
    {
        var started = At.AddSeconds(-seconds);
        var run = Item(started.AddSeconds(-1), started, null, null);
        _running.Add(run);
        _overran = run.Id;
    }

    [Given("a run of the pipeline was queued {int} seconds ago and has not started")]
    public void ARunWasQueued(int seconds) => _running.Add(Item(At.AddSeconds(-seconds), null, null, null));

    [Given("the pipeline's ended runs took {string} seconds")]
    public void TheEndedRunsTook(string seconds)
    {
        var ended = At.AddHours(-1);
        foreach (var took in seconds.Split(", ").Select(value => int.Parse(value, CultureInfo.InvariantCulture)))
        {
            ended = ended.AddMinutes(-10);
            _ended.Add(Item(ended.AddSeconds(-took - 1), ended.AddSeconds(-took), ended, null));
        }
    }

    [Given("the schedule was due {int} seconds ago and no fire was seen")]
    public void TheScheduleWasDue(int seconds) => _due = At.AddSeconds(-seconds);

    [Given("the schedule was due {int} seconds ago and a fire for that due time started and has not ended")]
    public void TheScheduleWasDueAndFired(int seconds)
    {
        _due = At.AddSeconds(-seconds);
        _running.Add(Item(_due.Value.AddSeconds(1), _due.Value.AddSeconds(2), null, _due));
    }

    [Given("a fixed DateWindow evaluation that ended {int} seconds ago after an hour")]
    public void AFixedWindow(int seconds) => _window = new DateWindowEvaluationConfiguration
    {
        Id = _windowId,
        Name = "Load window",
        Implementation = "DateWindow",
        WindowKind = "Fixed",
        StartsAt = At.AddSeconds(-seconds).AddHours(-1),
        EndsAt = At.AddSeconds(-seconds),
        TimeZone = "UTC",
    };

    [Given("the window evaluation is not there")]
    public void TheWindowIsNotThere() => _window = null;

    [Given("the window evaluation is an HCL-LCL evaluation")]
    public void TheWindowIsAnHclLcl() => _window = new HclLclEvaluationConfiguration { Id = _windowId, Name = "Rows out of bounds", Implementation = "HclLcl" };

    private ExecutionMonitorEvaluationConfiguration Read()
    {
        using var document = JsonDocument.Parse(_json);
        var read = Type.ReadConfiguration(Evaluation, document.RootElement, NullLogger.Instance);
        Assert.True(read.IsSuccess, read.CurrentMessage);
        var configuration = Assert.IsType<ExecutionMonitorEvaluationConfiguration>(read.ShouldHaveSucceeded());
        configuration.Name = Evaluation;
        configuration.Id = Guid.Parse("0193e5a0-0000-7000-8000-000000009503");
        return configuration;
    }

    [When("the pipeline is measured")]
    public Task ThePipelineIsMeasured() => Measure(new PipelineWatch(_subjectId, "Nightly load", _tenantId, At, null, 0, TimeSpan.Zero, 0, TimeSpan.Zero));

    [When("the schedule is measured")]
    public Task TheScheduleIsMeasured() => Measure(new ScheduleWatch(_subjectId, "Nightly", _tenantId, At, _due, null, 0));

    private async Task Measure(IEvaluationSubject subject)
    {
        var configuration = Read();
        var check = await Type.Check(configuration, _services.Object, NullLogger.Instance, TestContext.Current.CancellationToken);
        Assert.True(check.IsSuccess, check.CurrentMessage);
        var built = new ExecutionMonitorEvaluatorFactory(_executions.Object, _evaluations.Object, NullLogger<ExecutionMonitorEvaluatorFactory>.Instance).Create(configuration);
        Assert.True(built.IsSuccess, built.CurrentMessage);
        var measured = await Assert.IsType<ExecutionMonitorEvaluator>(built.ShouldHaveSucceeded()).Measure(subject, TestContext.Current.CancellationToken);
        Assert.True(measured.IsSuccess, measured.CurrentMessage);
        _measured = Assert.IsType<Measurement>(measured.ShouldHaveSucceeded());
    }

    [When("the ExecutionMonitor configuration is read and checked")]
    public async Task ItIsReadAndChecked()
    {
        using var document = JsonDocument.Parse(_json);
        var read = Type.ReadConfiguration(Evaluation, document.RootElement, NullLogger.Instance);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } configuration)
        {
            _refused = read.WithoutValue();
            return;
        }

        configuration.Name = Evaluation;
        _refused = await Type.Check(configuration, _services.Object, NullLogger.Instance, TestContext.Current.CancellationToken);
    }

    [When("the ExecutionMonitor type registers with nothing stated")]
    public void ItRegistersWithNothingStated() => _registered = Register(new ConfigurationManager());

    [When("the ExecutionMonitor type registers with the default overridden to {int}")]
    public void ItRegistersOverridden(int seconds) => _registered = Overridden(seconds, new ConfigurationManager());

    [When("the ExecutionMonitor type registers with the default overridden to {int} and its configuration stating {int}")]
    public void ItRegistersOverriddenAndStated(int seconds, int stated)
    {
        var configuration = new ConfigurationManager();
        configuration[$"{Monitor.ConfigurationKey}:{ExecutionMonitorEvaluationType.SweepSeconds}"] = stated.ToString(CultureInfo.InvariantCulture);
        _registered = Overridden(seconds, configuration);
    }

    // The override is process-wide: the declared value is put back before the step ends, and no other scenario of the process registers the type.
    private static ExecutionMonitorSettings Overridden(int seconds, ConfigurationManager configuration)
    {
        ServiceTypeDefaults.Override(Monitor, ExecutionMonitorEvaluationType.SweepSeconds, seconds);
        try
        {
            return Register(configuration);
        }
        finally
        {
            ServiceTypeDefaults.Override(Monitor, ExecutionMonitorEvaluationType.SweepSeconds, DeclaredSeconds);
        }
    }

    // The type's services as EvaluationTypes' Registration adds them, over the domain's own provider it decorates.
    private static ExecutionMonitorSettings Register(ConfigurationManager configuration)
    {
        var services = new ServiceCollection();
        services.AddScoped<IEvaluationServiceProvider>(_ => new EvaluationServiceProvider(NullLogger<EvaluationServiceProvider>.Instance));
        var builder = new Mock<IHostApplicationBuilder>();
        builder.Setup(host => host.Services).Returns(services);
        builder.Setup(host => host.Configuration).Returns(configuration);
        var wired = Assert.IsAssignableFrom<IEvaluationTypeWiring>(Type).RegisterTypeServices(builder.Object, NullLoggerFactory.Instance);
        Assert.True(wired.IsSuccess, wired.CurrentMessage);
        Assert.Single(services, service => service.ServiceType == typeof(IExecutionMonitorSubjects));
        return Assert.IsType<ExecutionMonitorSettings>(Assert.Single(services, service => service.ServiceType == typeof(ExecutionMonitorSettings)).ImplementationInstance);
    }

    private Measurement Last() => Assert.IsType<Measurement>(_measured);

    private object? Measured(string field)
    {
        Assert.True(Last().IsJudged, Last().Detail);
        Assert.True(Last().Values.TryGetValue(field, out var value), $"nothing measured as {field}");
        return value;
    }

    [Then("the evaluation type {string} judges exactly {string}")]
    public static void ItJudgesExactly(string name, string subjects) =>
        Assert.Equal(subjects.Split(", "), EvaluationTypes.ByName(name).Judges.Select(subject => subject.Name).Order(StringComparer.Ordinal));

    [Then("the ExecutionMonitor member {string} takes {string}")]
    public static void ItsMemberTakes(string member, string choices) =>
        Assert.Equal(choices.Split(", ").Order(StringComparer.Ordinal), Assert.Single(Type.ConfigurationFields, field => string.Equals(field.Name, member, StringComparison.Ordinal)).Choices.Order(StringComparer.Ordinal));

    [Then("the ExecutionMonitor measured {string} is true")]
    public void TheMeasuredIsTrue(string field) => Assert.True(Assert.IsType<bool>(Measured(field)));

    [Then("the ExecutionMonitor measured {string} is false")]
    public void TheMeasuredIsFalse(string field) => Assert.False(Assert.IsType<bool>(Measured(field)));

    [Then("the ExecutionMonitor measured {string} is {int} seconds")]
    public void TheMeasuredIsSeconds(string field, int seconds) => Assert.Equal(TimeSpan.FromSeconds(seconds), Assert.IsType<TimeSpan>(Measured(field)));

    [Then("the ExecutionMonitor measured {string} is {int} runs")]
    public void TheMeasuredIsRuns(string field, int runs) => Assert.Equal(runs, Assert.IsType<long>(Measured(field)));

    [Then("the ExecutionMonitor measured {string} is not measured")]
    public void TheMeasuredIsNotMeasured(string field)
    {
        Assert.True(Last().IsJudged, Last().Detail);
        Assert.False(Last().Values.ContainsKey(field), $"{field} was measured");
    }

    [Then("the occurrence is the run that overran")]
    public void TheOccurrenceIsTheRun() => Assert.Equal(Assert.IsType<Guid>(_overran).ToString("D"), Last().OccurrenceKey);

    [Then("the occurrence is the due time")]
    public void TheOccurrenceIsTheDueTime() => Assert.Equal(Assert.IsType<DateTimeOffset>(_due).ToString("O", CultureInfo.InvariantCulture), Last().OccurrenceKey);

    [Then("the occurrence is the window's start")]
    public void TheOccurrenceIsTheWindowStart() =>
        Assert.Equal(Assert.IsType<DateTimeOffset>(Assert.IsType<DateWindowEvaluationConfiguration>(_window).StartsAt).ToString("O", CultureInfo.InvariantCulture), Last().OccurrenceKey);

    [Then("the occurrence is none")]
    public void TheOccurrenceIsNone() => Assert.Equal(string.Empty, Last().OccurrenceKey);

    [Then("the ExecutionMonitor does not judge it, because {string}")]
    public void ItIsNotJudged(string reason)
    {
        Assert.False(Last().IsJudged, "it was judged");
        Assert.Equal(reason, Assert.IsAssignableFrom<INotJudgedReason>(Last().NotJudged).Name);
    }

    [Then("the ExecutionMonitor configuration is refused with {string}")]
    public void ItIsRefusedWith(string code)
    {
        var refused = Assert.IsAssignableFrom<Result>(_refused);
        Assert.True(refused.IsFailure, $"the ExecutionMonitor configuration {_json} was not refused");
        Assert.Equal(code, Assert.IsAssignableFrom<Fdw.Results.Abstractions.IResultCode>(refused.Code).Name);
    }

    [Then("its sweeps pass every {int} seconds")]
    public void TheyPassEvery(int seconds) => Assert.Equal(seconds, Assert.IsType<ExecutionMonitorSettings>(_registered).SweepSeconds);
}
