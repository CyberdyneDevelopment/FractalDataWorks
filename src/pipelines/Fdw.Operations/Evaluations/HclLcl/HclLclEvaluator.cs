using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations.HclLcl;

/// <summary>
/// Measures a subject for HCL-LCL (FDW-9501): the number the subject reports for the measured fact, against the control limits of the evaluation's source. A source that
/// computes its limits reads the samples before the new one is kept, so a value is never inside its own limits. A rule matches on <c>outside</c>, <c>aboveHigh</c> or
/// <c>belowLow</c>, or on the value itself.
/// </summary>
public sealed class HclLclEvaluator : EvaluatorBase<IEvaluationSubject, HclLclEvaluationConfiguration>
{
    /// <summary>The value of the measured fact, as a number; a duration in milliseconds.</summary>
    public const string Value = "value";

    /// <summary>The mean of the samples the limits were computed from.</summary>
    public const string Mean = "mean";

    /// <summary>The standard deviation of those samples.</summary>
    public const string Sigma = "sigma";

    /// <summary>The high control limit.</summary>
    public const string HighLimit = "highLimit";

    /// <summary>The low control limit.</summary>
    public const string LowLimit = "lowLimit";

    /// <summary>Whether the value is above the high limit.</summary>
    public const string AboveHigh = "aboveHigh";

    /// <summary>Whether the value is below the low limit.</summary>
    public const string BelowLow = "belowLow";

    /// <summary>Whether the value is above the high limit or below the low one.</summary>
    public const string Outside = "outside";

    /// <summary>How many samples the limits were computed from.</summary>
    public const string Samples = "samples";

    /// <summary>The fields the type measures.</summary>
    public static readonly IReadOnlyList<EvaluationField> Fields =
    [
        new EvaluationField(Value, EvaluationValueKinds.ByName("Number"), string.Empty, "The value of the measured fact, as a number; a duration in milliseconds."),
        new EvaluationField(Mean, EvaluationValueKinds.ByName("Number"), string.Empty, "The mean of the samples the limits were computed from; none for stated limits."),
        new EvaluationField(Sigma, EvaluationValueKinds.ByName("Number"), string.Empty, "The standard deviation of those samples; none for stated limits."),
        new EvaluationField(HighLimit, EvaluationValueKinds.ByName("Number"), string.Empty, "The high control limit; none when there is none."),
        new EvaluationField(LowLimit, EvaluationValueKinds.ByName("Number"), string.Empty, "The low control limit; none when there is none."),
        new EvaluationField(AboveHigh, EvaluationValueKinds.ByName("Flag"), string.Empty, "Whether the value is above the high limit."),
        new EvaluationField(BelowLow, EvaluationValueKinds.ByName("Flag"), string.Empty, "Whether the value is below the low limit."),
        new EvaluationField(Outside, EvaluationValueKinds.ByName("Flag"), string.Empty, "Whether the value is above the high limit or below the low one."),
        new EvaluationField(Samples, EvaluationValueKinds.ByName("Count"), "samples", "How many samples the limits were computed from; zero for stated limits."),
    ];

    private readonly IControlLimitSource _source;
    private readonly IEvaluationSamples _samples;
    private readonly HclLclSettings _settings;

    /// <summary>Initializes a new instance of the <see cref="HclLclEvaluator"/> class.</summary>
    /// <param name="configuration">The evaluation's configuration.</param>
    /// <param name="source">The limit source its factory found for it.</param>
    /// <param name="samples">The samples it reads and keeps.</param>
    /// <param name="settings">The HCL-LCL settings the host states.</param>
    /// <param name="logger">The logger.</param>
    public HclLclEvaluator(HclLclEvaluationConfiguration configuration, IControlLimitSource source, IEvaluationSamples samples, HclLclSettings settings, ILogger<HclLclEvaluator> logger)
        : base(configuration, logger)
    {
        _source = source;
        _samples = samples;
        _settings = settings;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<Measurement>> Measure(IEvaluationSubject subject, CancellationToken cancellationToken = default)
    {
        var fact = Configuration.MeasuredFact;
        if (HclLclChecks.NumberFact(subject.SubjectType, fact)?.Kind.Number(subject.Facts.GetValueOrDefault(fact)) is not { } value)
        {
            return Result<Measurement>.Succeeded(Measurement.NotJudgedFor(
                NotJudgedReasons.ByName("FactNotMeasured"), $"{subject.Kind.Name} {subject.SubjectId} reports no value of {fact}"));
        }

        var series = new EvaluationSampleSeries(subject.TenantId, Configuration.Id, subject.Kind.Name, subject.SubjectId, fact);
        var history = await History(series, cancellationToken).ConfigureAwait(false);
        if (!history.HasSucceeded(out var historyValue) || historyValue is not { } samples)
        {
            return history.PassUp<Measurement>();
        }

        var kept = await Keep(new EvaluationSample(series, value, subject.At, subject.RunId), cancellationToken).ConfigureAwait(false);
        if (!kept.IsSuccess)
        {
            return kept.PassUp<Measurement>();
        }

        var needed = _source.SamplesNeeded(Configuration);
        if (samples.Count < needed)
        {
            EvaluationLog<EvaluatorBase<IEvaluationSubject, HclLclEvaluationConfiguration>>.SamplesTooFew(Logger, Configuration.Name, subject.Kind.Name, subject.SubjectId, fact, samples.Count, needed);
            return Result<Measurement>.Succeeded(Measurement.NotJudgedFor(
                NotJudgedReasons.ByName("SamplesTooFew"), $"{samples.Count} samples of {fact} are kept on {subject.Kind.Name} {subject.SubjectId}; {needed} are needed"));
        }

        return Result<Measurement>.Succeeded(Measured(subject, value, _source.Limits(Configuration, samples), samples.Count));
    }

    // The samples the source reads, before the new one is kept; none for a source that reads none.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<IReadOnlyList<double>>> History(EvaluationSampleSeries series, CancellationToken cancellationToken)
        => _source.ReadsSamples
            ? _samples.Newest(series, _source.SamplesRead(Configuration), cancellationToken)
            : Task.FromResult<Result<IReadOnlyList<double>>>(Result<IReadOnlyList<double>>.Succeeded([]));

    // Keeps the new sample, then removes the ones past the number the host keeps.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Keep(EvaluationSample sample, CancellationToken cancellationToken)
    {
        var kept = await _samples.Keep(sample, cancellationToken).ConfigureAwait(false);
        return !kept.IsSuccess ? kept : await _samples.Trim(sample.Series, _settings.SamplesKeptPerSubject, cancellationToken).ConfigureAwait(false);
    }

    private Measurement Measured(IEvaluationSubject subject, double value, ControlLimits limits, int samples)
    {
        var above = limits.High is { } high && value > high;
        var below = limits.Low is { } low && value < low;
        EvaluationLog<EvaluatorBase<IEvaluationSubject, HclLclEvaluationConfiguration>>.HclLclMeasured(Logger, Configuration.Name, subject.SubjectId, value, limits.Low, limits.High, samples, above || below);
        return Measurement.Of(new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [Value] = value,
            [Mean] = limits.Mean,
            [Sigma] = limits.Sigma,
            [HighLimit] = limits.High,
            [LowLimit] = limits.Low,
            [AboveHigh] = above,
            [BelowLow] = below,
            [Outside] = above || below,
            [Samples] = (long)samples,
        });
    }
}
