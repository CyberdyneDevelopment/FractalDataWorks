using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Operations.Evaluations.HclLcl;

/// <summary>
/// The HCL-LCL evaluation type (FDW-9501): whether a number a subject reports, such as a connection check's latency or a component run's rows out, falls above a high
/// control limit or below a low one. The limits are stated, or computed from the samples the evaluation keeps of the fact on the subject. It judges every subject that
/// reports a fact whose kind is a number.
/// </summary>
[Implementation(typeof(EvaluationTypes), "HclLcl")]
public sealed class HclLclEvaluationType : EvaluationTypeOptionBase<IEvaluationSubject, HclLclEvaluator, HclLclEvaluatorFactory, HclLclEvaluationConfiguration>
{
    /// <summary>The setting that says how many samples of a fact are kept on a subject for each evaluation.</summary>
    public const string SamplesKeptPerSubject = "SamplesKeptPerSubject";

    // The default a host changes with ServiceTypeDefaults.Override before Register, or in its configuration under the type's key.
    private static readonly IReadOnlyDictionary<string, object> Defaults = ServiceTypeDefaults.With(EvaluationPermissions.Defaults, (SamplesKeptPerSubject, 500));

    /// <summary>Initializes a new instance of the <see cref="HclLclEvaluationType"/> class.</summary>
    public HclLclEvaluationType()
        : base(
            "HclLcl",
            "HCL-LCL",
            "Whether a number a subject reports falls above a high control limit or below a low one; the limits are stated, or computed from the samples kept of it.",
            judges: [.. EvaluationSubjects.All().Where(subject => subject.Facts.Any(fact => fact.Kind.IsNumber)).Select(subject => subject.Name)],
            fields: HclLclEvaluator.Fields,
            configurationFields:
            [
                new EvaluationConfigurationField(nameof(HclLclEvaluationConfiguration.MeasuredFact), typeof(string), true, "The fact measured, one a judged subject reports as a number.", []),
                new EvaluationConfigurationField(
                    nameof(HclLclEvaluationConfiguration.LimitSource), typeof(string), true, "Where the control limits come from.", [.. ControlLimitSources.All().Select(source => source.Name)]),
                new EvaluationConfigurationField(nameof(HclLclEvaluationConfiguration.HighLimit), typeof(double), false, "The high control limit, for Stated limits.", []),
                new EvaluationConfigurationField(nameof(HclLclEvaluationConfiguration.LowLimit), typeof(double), false, "The low control limit, for Stated limits.", []),
                new EvaluationConfigurationField(
                    nameof(HclLclEvaluationConfiguration.SigmaMultiplier), typeof(double), false, "How many standard deviations from the mean Computed limits are put.", []),
                new EvaluationConfigurationField(nameof(HclLclEvaluationConfiguration.SampleCount), typeof(int), false, "How many of the newest samples Computed limits read.", []),
                new EvaluationConfigurationField(nameof(HclLclEvaluationConfiguration.MinimumSamples), typeof(int), false, "How many samples Computed limits need before they judge.", []),
            ])
    {
    }

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> DeclaredDefaults => Defaults;

    /// <inheritdoc/>
    /// <remarks>
    /// The fact must be one a judged subject reports as a number (<c>EvaluationFactNotReported</c>, OPS-20022), the source an option (<c>EvaluationConfigurationInvalid</c>),
    /// and the members must fit the source (<c>ControlLimitsInvalid</c>, OPS-20027).
    /// </remarks>
    [ReturnsResultCodes(20020, 20022, 20027, 91010)]
    public override Task<Result> Check(IEvaluationConfiguration configuration, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (configuration is not HclLclEvaluationConfiguration hclLcl)
        {
            return Task.FromResult(Refused(configuration.Name, nameof(HclLclEvaluationConfiguration), "is not an HCL-LCL evaluation's configuration", logger));
        }

        if (!Judges.Any(subject => HclLclChecks.NumberFact(subject, hclLcl.MeasuredFact) is not null))
        {
            return Task.FromResult(HclLclChecks.FactNotReported(hclLcl.Name, hclLcl.MeasuredFact, "any subject an HCL-LCL evaluation judges", logger));
        }

        return Task.FromResult(HclLclChecks.Limits(hclLcl, services.GetRequiredService<HclLclSettings>().SamplesKeptPerSubject, logger).WithoutValue());
    }

    /// <inheritdoc/>
    /// <remarks>A kind is refused (<c>EvaluationFactNotReported</c>, OPS-20022) when none of the subjects judged at it reports the fact as a number.</remarks>
    [ReturnsResultCodes(20020, 20022)]
    public override Result CheckAttach(IEvaluationConfiguration configuration, IEvaluationSubjectKind kind, ILogger logger)
    {
        if (configuration is not HclLclEvaluationConfiguration hclLcl)
        {
            return Refused(configuration.Name, nameof(HclLclEvaluationConfiguration), "is not an HCL-LCL evaluation's configuration", logger);
        }

        return Judges.Any(subject => subject.AttachesAt.Any(attached => string.Equals(attached.Name, kind.Name, StringComparison.Ordinal))
                && HclLclChecks.NumberFact(subject, hclLcl.MeasuredFact) is not null)
            ? Result.Succeeded()
            : HclLclChecks.FactNotReported(hclLcl.Name, hclLcl.MeasuredFact, $"the subjects judged at {kind.Name}", logger);
    }

    /// <inheritdoc/>
    /// <remarks>The number of samples kept, read once into <see cref="HclLclSettings"/>, and the store of the samples on the operational store.</remarks>
    [ReturnsResultCodes(91010)]
    [ReturnsResultCodeRange(61033, 61034)]
    [ReturnsResultCodeRange(61036, 61037)]
    protected override Result<IHostApplicationBuilder> RegisterOwnServices(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory)
    {
        var kept = DeclaredSetting.ConfiguredCount(
            builder, ConfigurationKey, this, SamplesKeptPerSubject, (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<HclLclEvaluationType>());
        if (!kept.HasSucceeded(out var keptValue))
        {
            return kept.PassUp<IHostApplicationBuilder>();
        }

        builder.Services.TryAddSingleton(new HclLclSettings(keptValue));
        builder.Services.TryAddScoped<IEvaluationSamples>(sp => new EvaluationSampleStore(
            sp.GetRequiredService<IDataGatewayProvider>(), sp.GetRequiredService<IHostPipelineRuns>().OperationalConnection, sp.GetService<ILogger<EvaluationSampleStore>>()));
        return Result<IHostApplicationBuilder>.Succeeded(builder);
    }
}
