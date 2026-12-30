using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Evaluations;
using Fdw.Operations.Evaluations.Dates;
using Fdw.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Operations.Tests.Steps;

/// <summary>
/// The steps of DateEvaluations.feature (FDW-9500): each configuration is read from JSON by the real type, checked by its Check, built by its real factory, and the
/// evaluator measures a real <see cref="PipelineRun"/> subject.
/// </summary>
[Binding]
internal sealed class DateEvaluationSteps
{
    private const string Evaluation = "When";

    private readonly Mock<IServiceProvider> _services = new();
    private string _type = string.Empty;
    private string _json = string.Empty;
    private Result? _refused;
    private Func<IEvaluationConfiguration, PipelineRun, Task<Result<Measurement>>>? _measure;
    private Measurement? _measured;

    private static IEvaluationType TypeOf(string name)
    {
        var type = EvaluationTypes.ByName(name);
        Assert.NotSame(EvaluationTypes.NotFound, type);
        return type;
    }

    private static DateTimeOffset Moment(string at) => DateTimeOffset.Parse(at, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    private static string Texts(string list) => string.Join(",", list.Split(", ").Select(text => $"\"{text}\""));

    private IEvaluationConfiguration Read()
    {
        using var document = JsonDocument.Parse(_json);
        var read = TypeOf(_type).ReadConfiguration(Evaluation, document.RootElement, NullLogger.Instance);
        Assert.True(read.IsSuccess, read.CurrentMessage);
        var configuration = Assert.IsAssignableFrom<IEvaluationConfiguration>(read.ShouldHaveSucceeded());
        configuration.Name = Evaluation;
        return configuration;
    }

    [Given("a Date evaluation of the moment {string} in {string} at the granularity {string}")]
    public void ADateEvaluation(string moment, string zone, string granularity)
    {
        _type = "Date";
        _measure = (configuration, subject) => Measure(new DateEvaluatorFactory(NullLogger<DateEvaluatorFactory>.Instance).Create(Assert.IsType<DateEvaluationConfiguration>(configuration)), subject);
        _json = $"{{\"moment\":\"{moment}\",\"timeZone\":\"{zone}\",\"granularity\":\"{granularity}\"}}";
    }

    [Given("a Recurring DateWindow evaluation on {string} from {string} to {string} in {string}")]
    public void ARecurringWindow(string days, string from, string to, string zone)
    {
        _type = "DateWindow";
        _measure = Window;
        _json = $"{{\"windowKind\":\"Recurring\",\"days\":[{Texts(days)}],\"fromTime\":\"{from}\",\"toTime\":\"{to}\",\"timeZone\":\"{zone}\"}}";
    }

    [Given("a Fixed DateWindow evaluation from {string} to {string} in {string}")]
    public void AFixedWindow(string starts, string ends, string zone)
    {
        _type = "DateWindow";
        _measure = Window;
        _json = $"{{\"windowKind\":\"Fixed\",\"startsAt\":\"{starts}\",\"endsAt\":\"{ends}\",\"timeZone\":\"{zone}\"}}";
    }

    [Given(@"^the (Date|DateWindow) configuration (.+)$")]
    public void TheConfiguration(string type, string json)
    {
        _type = type;
        _json = json.Trim();
    }

    [When("a pipeline run of {string} is measured")]
    public async Task APipelineRunIsMeasured(string at)
    {
        var configuration = Read();
        var check = await TypeOf(_type).Check(configuration, _services.Object, NullLogger.Instance, TestContext.Current.CancellationToken);
        Assert.True(check.IsSuccess, check.CurrentMessage);
        var subject = new PipelineRun(Guid.NewGuid(), "Nightly", Guid.NewGuid(), Guid.NewGuid(), Moment(at), "Succeeded", null, null, Moment(at), null, null, null, null, null, "Nightly");
        var measured = await Assert.IsType<Func<IEvaluationConfiguration, PipelineRun, Task<Result<Measurement>>>>(_measure)(configuration, subject);
        Assert.True(measured.IsSuccess, measured.CurrentMessage);
        _measured = measured.ShouldHaveSucceeded();
    }

    private static Task<Result<Measurement>> Window(IEvaluationConfiguration configuration, PipelineRun subject) =>
        Measure(new DateWindowEvaluatorFactory(NullLogger<DateWindowEvaluatorFactory>.Instance).Create(Assert.IsType<DateWindowEvaluationConfiguration>(configuration)), subject);

    private static async Task<Result<Measurement>> Measure<TEvaluator>(Result<TEvaluator> built, PipelineRun subject)
        where TEvaluator : IEvaluator<IEvaluationSubject>
    {
        Assert.True(built.IsSuccess, built.CurrentMessage);
        return await Assert.IsAssignableFrom<TEvaluator>(built.ShouldHaveSucceeded()).Measure(subject, TestContext.Current.CancellationToken);
    }

    [When("it is read and checked")]
    public async Task ItIsReadAndChecked()
    {
        using var document = JsonDocument.Parse(_json);
        var read = TypeOf(_type).ReadConfiguration(Evaluation, document.RootElement, NullLogger.Instance);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } configuration)
        {
            _refused = read.WithoutValue();
            return;
        }

        configuration.Name = Evaluation;
        _refused = await TypeOf(_type).Check(configuration, _services.Object, NullLogger.Instance, TestContext.Current.CancellationToken);
    }

    private object? Measured(string field)
    {
        var measured = Assert.IsType<Measurement>(_measured);
        Assert.True(measured.IsJudged, measured.Detail);
        Assert.True(measured.Values.TryGetValue(field, out var value), $"nothing measured as {field}");
        return value;
    }

    [Then("the measured {string} is {string}")]
    public void TheMeasuredIs(string field, string expected)
    {
        var value = Measured(field);
        Assert.Equal(expected, value is TimeSpan span ? span.ToString("c", CultureInfo.InvariantCulture) : Assert.IsType<string>(value));
    }

    [Then("the measured {string} is the moment {string}")]
    public void TheMeasuredIsTheMoment(string field, string expected) => Assert.Equal(Moment(expected), Assert.IsType<DateTimeOffset>(Measured(field)));

    [Then("the measured {string} is true")]
    public void TheMeasuredIsTrue(string field) => Assert.True(Assert.IsType<bool>(Measured(field)));

    [Then("the measured {string} is false")]
    public void TheMeasuredIsFalse(string field) => Assert.False(Assert.IsType<bool>(Measured(field)));

    [Then("it is refused with {string}")]
    public void ItIsRefusedWith(string code)
    {
        var refused = Assert.IsAssignableFrom<Result>(_refused);
        Assert.True(refused.IsFailure, $"the {_type} configuration {_json} was not refused");
        Assert.Equal(code, Assert.IsAssignableFrom<Fdw.Results.Abstractions.IResultCode>(refused.Code).Name);
    }

    [Then("the configuration written back states the days {string}")]
    public void TheDaysWrittenBack(string days)
    {
        var written = TypeOf(_type).WriteConfiguration(Read(), NullLogger.Instance);
        Assert.True(written.IsSuccess, written.CurrentMessage);
        Assert.Equal(days.Split(", "), Assert.IsAssignableFrom<JsonObject>(written.ShouldHaveSucceeded())["days"]!.AsArray().Select(day => day!.GetValue<string>()));
    }

    [Then("the evaluation type {string} judges every subject and attaches at every kind")]
    public static void JudgesEverySubject(string name)
    {
        var type = TypeOf(name);
        Assert.Equal(EvaluationSubjects.All().Select(subject => subject.Name).Order(StringComparer.Ordinal), type.Judges.Select(subject => subject.Name).Order(StringComparer.Ordinal));
        Assert.All(EvaluationSubjectKinds.All(), kind => Assert.True(type.CanAttachAt(kind), $"{name} does not attach at {kind.Name}"));
    }

    [Then("the member {string} of {string} takes {string}")]
    public static void TheMemberTakes(string member, string type, string choices) =>
        Assert.Equal(
            choices.Split(", ").Order(StringComparer.Ordinal),
            Assert.Single(TypeOf(type).ConfigurationFields, field => string.Equals(field.Name, member, StringComparison.Ordinal)).Choices.Order(StringComparer.Ordinal));
}
