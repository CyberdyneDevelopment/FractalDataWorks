using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Logging;
using Fdw.ServiceTypes;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>
/// Resolves the FDW-level federation settings when the data services register (FDW-6901), through the one declared-defaults mechanism
/// (<see cref="DeclaredSetting"/>): the value the host's configuration states wins, else the host's <see cref="ServiceTypeDefaults.Override"/>,
/// else the value the option declares.
/// </summary>
/// <remarks>
/// <para>The keys, under <see cref="Section"/>:</para>
/// <list type="bullet">
/// <item><c>DefaultStrategy</c>: the <c>FederationStrategies</c> member a Federated or Graph data set that states none reads under. Declared on
/// the Federated data set kind (<see cref="DataSetDeclaredDefaults.FederationDefaultStrategy"/>, Optimized).</item>
/// <item><c>Strategies:&lt;strategy&gt;:ReadsInParallel</c>, <c>MaxParallelReads</c> and <c>OrdersSources</c>: one strategy's values. Declared
/// on each strategy (<see cref="FederationStrategyDefaults"/>): Sequential reads one source at a time in declared order; Parallel reads at most
/// 4 at once; Optimized reads at most 4 at once in Priority order.</item>
/// </list>
/// <para>
/// A data set's own value wins over all of these. A stated value that cannot be used refuses registration and names its key: a true/false
/// value that is neither and a read limit that is not a whole number of at least one (the mechanism's own codes), and a default strategy that
/// is not a <c>FederationStrategies</c> member, a strategy under <c>Strategies</c> that is not one, or an option a strategy does not have
/// (DATA-21209). None is skipped or read as another value.
/// </para>
/// </remarks>
public static class FederationSettingsConfiguration
{
    /// <summary>The configuration section a host states the federation settings in.</summary>
    public const string Section = "DataStores:Federation";

    private const string StrategiesKey = "Strategies";

    private static readonly string[] Options =
        [FederationStrategyDefaults.ReadsInParallel, FederationStrategyDefaults.MaxParallelReads, FederationStrategyDefaults.OrdersSources];

    /// <summary>Resolves the settings for the host being built.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="builder">The host being built, whose configuration is read.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The settings, every strategy's values resolved; or the refusal naming the key whose value cannot be used.</returns>
    [ReturnsResultCodes(21209, 91010)]
    [ReturnsResultCodeRange(61033, 61037)]
    [ReturnsResultCodeRange(61047, 61048)]
    public static Result<FederationSettings> Read<TOwner>(IHostApplicationBuilder builder, ILogger<TOwner> logger)
    {
        var stated = Unknown(builder, logger);
        if (!stated.IsSuccess) return stated.PassUp<FederationSettings>();

        var defaultStrategy = DeclaredSetting.ConfiguredName(
            builder, "DataStores", DataSetTypes.ByName("Federated"), DataSetDeclaredDefaults.FederationDefaultStrategy, logger);
        if (!defaultStrategy.HasSucceeded(out var defaultStrategyValue) || defaultStrategyValue is null)
            return defaultStrategy.PassUp<FederationSettings>();
        if (!IsStrategy(defaultStrategyValue))
            return Failure.From(DataGatewayLogger<TOwner>.FederationSettingInvalid(logger, $"{Section}:DefaultStrategy", defaultStrategyValue, $"a federation strategy ({Names()})"));

        var strategies = new Dictionary<string, FederationStrategySettings>(StringComparer.OrdinalIgnoreCase);
        foreach (var strategy in FederationStrategies.All())
        {
            var resolved = Strategy(builder, strategy, logger);
            if (!resolved.HasSucceeded(out var resolvedValue) || resolvedValue is null)
                return resolved.PassUp<FederationSettings>();
            strategies[strategy.Name] = resolvedValue;
        }

        return Result<FederationSettings>.Succeeded(new FederationSettings(defaultStrategyValue, strategies));
    }

    // One strategy's values: each the configuration's, else the host's override, else the strategy's declared one.
    [ReturnsResultCodes(61047, 91010)]
    [ReturnsResultCodeRange(61033, 61037)]
    private static Result<FederationStrategySettings> Strategy<TOwner>(IHostApplicationBuilder builder, IFederationStrategy strategy, ILogger<TOwner> logger)
    {
        var section = $"{Section}:{StrategiesKey}:{strategy.Name}";
        var parallel = DeclaredSetting.ConfiguredFlag(builder, section, strategy, FederationStrategyDefaults.ReadsInParallel, logger);
        if (!parallel.HasSucceeded(out var parallelValue)) return parallel.PassUp<FederationStrategySettings>();
        var limit = DeclaredSetting.ConfiguredCount(builder, section, strategy, FederationStrategyDefaults.MaxParallelReads, logger);
        if (!limit.HasSucceeded(out var limitValue)) return limit.PassUp<FederationStrategySettings>();
        var ordered = DeclaredSetting.ConfiguredFlag(builder, section, strategy, FederationStrategyDefaults.OrdersSources, logger);
        if (!ordered.HasSucceeded(out var orderedValue)) return ordered.PassUp<FederationStrategySettings>();

        return Result<FederationStrategySettings>.Succeeded(new FederationStrategySettings(parallelValue, limitValue, orderedValue));
    }

    // A strategy or an option under Strategies the configuration states that is not one: refused, so a misspelt key never reads as "states none".
    [ReturnsResultCodes(21209)]
    private static Result Unknown<TOwner>(IHostApplicationBuilder builder, ILogger<TOwner> logger)
    {
        foreach (var strategy in builder.Configuration.GetSection($"{Section}:{StrategiesKey}").GetChildren())
        {
            var key = $"{Section}:{StrategiesKey}:{strategy.Key}";
            if (!IsStrategy(strategy.Key))
                return Failure.From(DataGatewayLogger<TOwner>.FederationSettingInvalid(logger, key, strategy.Key, $"a federation strategy ({Names()})"));

            if (strategy.GetChildren().FirstOrDefault(option => !Options.Contains(option.Key, StringComparer.OrdinalIgnoreCase)) is { } option)
                return Failure.From(DataGatewayLogger<TOwner>.FederationSettingInvalid(
                    logger, $"{key}:{option.Key}", option.Value ?? string.Empty, $"one of {string.Join(", ", Options)}"));
        }

        return Result.Succeeded();
    }

    private static bool IsStrategy(string name) => !ReferenceEquals(FederationStrategies.ByName(name), FederationStrategies.NotFound);

    private static string Names() => string.Join(", ", FederationStrategies.All().Select(strategy => strategy.Name));
}
