using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Evaluations;
using Fdw.Operations.Evaluations.HclLcl;
using Fdw.Operations.Tests.Evaluations;
using Fdw.Results;
using Fdw.ServiceTypes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The steps of HclLclEvaluations.feature (FDW-9501): each configuration is read from JSON by the real type, checked by its Check, built by its real factory over samples
/// held in memory, and the evaluator measures real <see cref="ComponentRun"/> and <see cref="ConnectionCheck"/> subjects, one subject each, a minute apart.
/// </summary>
[Binding]
internal sealed class HclLclEvaluationSteps
{
    private const string Evaluation = "Rows out of bounds";
    private const int DeclaredKept = 500;

    private static readonly DateTimeOffset First = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    private readonly Mock<IServiceProvider> _services = new();
    private readonly MemoryEvaluationSamples _samples = new();
    private readonly List<Measurement> _measured = [];
    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly Guid _subjectId = Guid.NewGuid();
    private HclLclSettings _settings = new(DeclaredKept);
    private string _json = string.Empty;
    private Result? _refused;
    private HclLclSettings? _registered;

    /// <summary>Initializes a new instance of the <see cref="HclLclEvaluationSteps"/> class.</summary>
    public HclLclEvaluationSteps() => _services.Setup(services => services.GetService(typeof(HclLclSettings))).Returns(() => _settings);

    private static IEvaluationType Type
    {
        get
        {
            var type = EvaluationTypes.ByName("HclLcl");
            Assert.NotSame(EvaluationTypes.NotFound, type);
            return type;
        }
    }

    private static HclLclEvaluationType HclLcl => Assert.IsType<HclLclEvaluationType>(Type);

    private HclLclEvaluationConfiguration Read()
    {
        using var document = JsonDocument.Parse(_json);
        var read = Type.ReadConfiguration(Evaluation, document.RootElement, NullLogger.Instance);
        Assert.True(read.IsSuccess, read.CurrentMessage);
        var configuration = Assert.IsType<HclLclEvaluationConfiguration>(read.ShouldHaveSucceeded());
        configuration.Name = Evaluation;
        configuration.Id = Guid.Parse("0193e5a0-0000-7000-8000-000000009501");
        return configuration;
    }

    [Given("the host keeps {int} samples of a fact on a subject")]
    public void TheHostKeeps(int kept) => _settings = new HclLclSettings(kept);

    [Given(@"^the HCL-LCL configuration (\{.+\})$")]
    public void TheConfiguration(string json) => _json = json.Trim();

    [When("a component run with {long} rows out is measured")]
    public Task AComponentRunIsMeasured(long rowsOut)
        => Measure(new ComponentRun(_subjectId, "Load", _tenantId, Guid.NewGuid(), First.AddMinutes(_measured.Count), 0, rowsOut, 0, null, null));

    [When("component runs with rows out {string} are measured")]
    public async Task ComponentRunsAreMeasured(string rowsOut)
    {
        foreach (var rows in rowsOut.Split(", "))
        {
            await AComponentRunIsMeasured(long.Parse(rows, CultureInfo.InvariantCulture));
        }
    }

    [When("a connection check with a latency of {int} milliseconds is measured")]
    public Task AConnectionCheckIsMeasured(int milliseconds)
        => Measure(new ConnectionCheck(_subjectId, "Warehouse", _tenantId, First.AddMinutes(_measured.Count), true, TimeSpan.FromMilliseconds(milliseconds)));

    [When("a connection check that never reached a probe is measured")]
    public Task AConnectionCheckWithNoProbeIsMeasured() => Measure(new ConnectionCheck(_subjectId, "Warehouse", _tenantId, First, false, null));

    private async Task Measure(IEvaluationSubject subject)
    {
        var configuration = Read();
        var check = await Type.Check(configuration, _services.Object, NullLogger.Instance, TestContext.Current.CancellationToken);
        Assert.True(check.IsSuccess, check.CurrentMessage);
        var built = new HclLclEvaluatorFactory(_samples, _settings, NullLogger<HclLclEvaluatorFactory>.Instance).Create(configuration);
        Assert.True(built.IsSuccess, built.CurrentMessage);
        var measured = await Assert.IsType<HclLclEvaluator>(built.ShouldHaveSucceeded()).Measure(subject, TestContext.Current.CancellationToken);
        Assert.True(measured.IsSuccess, measured.CurrentMessage);
        _measured.Add(Assert.IsType<Measurement>(measured.ShouldHaveSucceeded()));
    }

    [When("the HCL-LCL configuration is read and checked")]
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

    [When("the HCL-LCL type registers with nothing stated")]
    public void ItRegistersWithNothingStated() => _registered = Register(new ConfigurationManager());

    [When("the HCL-LCL type registers with the default overridden to {int}")]
    public void ItRegistersOverridden(int kept) => _registered = Overridden(kept, new ConfigurationManager());

    [When("the HCL-LCL type registers with the default overridden to {int} and its configuration stating {int}")]
    public void ItRegistersOverriddenAndStated(int kept, int stated)
    {
        var configuration = new ConfigurationManager();
        configuration[$"{HclLcl.ConfigurationKey}:{HclLclEvaluationType.SamplesKeptPerSubject}"] = stated.ToString(CultureInfo.InvariantCulture);
        _registered = Overridden(kept, configuration);
    }

    // The override is process-wide: the declared value is put back before the step ends, and no other scenario of the process registers the type.
    private static HclLclSettings Overridden(int kept, ConfigurationManager configuration)
    {
        ServiceTypeDefaults.Override(HclLcl, HclLclEvaluationType.SamplesKeptPerSubject, kept);
        try
        {
            return Register(configuration);
        }
        finally
        {
            ServiceTypeDefaults.Override(HclLcl, HclLclEvaluationType.SamplesKeptPerSubject, DeclaredKept);
        }
    }

    // The type's services as EvaluationTypes' Registration adds them, over the domain's own provider it decorates.
    private static HclLclSettings Register(ConfigurationManager configuration)
    {
        var services = new ServiceCollection();
        services.AddScoped<IEvaluationServiceProvider>(_ => new EvaluationServiceProvider(NullLogger<EvaluationServiceProvider>.Instance));
        var builder = new Mock<IHostApplicationBuilder>();
        builder.Setup(host => host.Services).Returns(services);
        builder.Setup(host => host.Configuration).Returns(configuration);
        var wired = Assert.IsAssignableFrom<IEvaluationTypeWiring>(Type).RegisterTypeServices(builder.Object, NullLoggerFactory.Instance);
        Assert.True(wired.IsSuccess, wired.CurrentMessage);
        return Assert.IsType<HclLclSettings>(Assert.Single(services, service => service.ServiceType == typeof(HclLclSettings)).ImplementationInstance);
    }

    private Measurement Last() => Assert.IsType<Measurement>(_measured.LastOrDefault());

    private object? Measured(string field)
    {
        Assert.True(Last().IsJudged, Last().Detail);
        Assert.True(Last().Values.TryGetValue(field, out var value), $"nothing measured as {field}");
        return value;
    }

    [Then("the evaluation type {string} is shown as {string}")]
    public static void TheTypeIsShownAs(string name, string displayName) => Assert.Equal(displayName, EvaluationTypes.ByName(name).DisplayName);

    [Then("it judges exactly the subjects that report a fact whose kind is a number, among them {string} and {string}")]
    public static void ItJudgesTheSubjectsWithANumber(string first, string second)
    {
        var judged = Type.Judges.Select(subject => subject.Name).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(EvaluationSubjects.All().Where(subject => subject.Facts.Any(fact => fact.Kind.IsNumber)).Select(subject => subject.Name).Order(StringComparer.Ordinal), judged);
        Assert.Contains(first, judged);
        Assert.Contains(second, judged);
    }

    [Then("its member {string} takes {string}")]
    public static void ItsMemberTakes(string member, string choices) =>
        Assert.Equal(choices.Split(", ").Order(StringComparer.Ordinal), Assert.Single(Type.ConfigurationFields, field => string.Equals(field.Name, member, StringComparison.Ordinal)).Choices.Order(StringComparer.Ordinal));

    [Then("the HCL-LCL measured {string} is {double}")]
    public void TheMeasuredIs(string field, double expected) => Assert.Equal(expected, Convert.ToDouble(Measured(field), CultureInfo.InvariantCulture), 9);

    [Then("the HCL-LCL measured {string} is true")]
    public void TheMeasuredIsTrue(string field) => Assert.True(Assert.IsType<bool>(Measured(field)));

    [Then("the HCL-LCL measured {string} is false")]
    public void TheMeasuredIsFalse(string field) => Assert.False(Assert.IsType<bool>(Measured(field)));

    [Then("the HCL-LCL measured {string} is none")]
    public void TheMeasuredIsNone(string field) => Assert.Null(Measured(field));

    [Then("each of them is not judged, because {string}")]
    public void EachIsNotJudged(string reason) => Assert.All(_measured, measured => NotJudged(measured, reason));

    [Then("it is not judged, because {string}")]
    public void ItIsNotJudged(string reason) => NotJudged(Last(), reason);

    private static void NotJudged(Measurement measured, string reason)
    {
        Assert.False(measured.IsJudged, "it was judged");
        Assert.Equal(reason, Assert.IsAssignableFrom<INotJudgedReason>(measured.NotJudged).Name);
    }

    [Then("the samples kept of {string} on the subject are {string}")]
    public void TheSamplesKeptAre(string fact, string values) =>
        Assert.Equal(
            values.Split(", ").Select(value => double.Parse(value, CultureInfo.InvariantCulture)),
            _samples.Kept.Where(sample => sample.Series.SubjectId == _subjectId && string.Equals(sample.Series.Fact, fact, StringComparison.Ordinal))
                .OrderByDescending(sample => sample.MeasuredAt).Select(sample => sample.Value));

    [Then("the HCL-LCL configuration is refused with {string}")]
    public void ItIsRefusedWith(string code)
    {
        var refused = Assert.IsAssignableFrom<Result>(_refused);
        Assert.True(refused.IsFailure, $"the HCL-LCL configuration {_json} was not refused");
        Assert.Equal(code, Assert.IsAssignableFrom<Fdw.Results.Abstractions.IResultCode>(refused.Code).Name);
    }

    [Then("attaching it at {string} answers {string}")]
    public void AttachingItAnswers(string kind, string answer)
    {
        var at = EvaluationSubjectKinds.ByName(kind);
        Assert.True(Type.CanAttachAt(at), $"HCL-LCL does not attach at {kind}");
        var attached = Type.CheckAttach(Read(), at, NullLogger.Instance);
        Assert.Equal(answer, attached.IsSuccess ? "Success" : Assert.IsAssignableFrom<Fdw.Results.Abstractions.IResultCode>(attached.Code).Name);
    }

    [Then("it keeps {int} samples of a fact on a subject")]
    public void ItKeeps(int kept) => Assert.Equal(kept, Assert.IsType<HclLclSettings>(_registered).SamplesKeptPerSubject);
}
