using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.RateLimiting.Abstractions;
using Fdw.Services.RateLimiting.Logging;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.RateLimiting;

/// <summary>
/// Reads the settings of one policy's allowance one after another, keeping the first one that cannot be used.
/// </summary>
/// <remarks>
/// Why it keeps the refusal instead of returning at the first one: the allowance is built from nine settings in one expression,
/// and the first setting that fails is the one named. Once one has failed no later setting is read, so the log carries one line
/// that names the one to fix.
/// </remarks>
internal sealed class RateLimitAllowanceReader
{
    private readonly IEffectiveSettingsProvider _settings;
    private readonly IRateLimitPolicy _policy;
    private readonly Guid? _tenantId;
    private readonly ILogger<RateLimitAllowanceReader> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RateLimitAllowanceReader"/> class.
    /// </summary>
    /// <param name="settings">The settings the allowance is resolved from.</param>
    /// <param name="policy">The policy whose allowance is read.</param>
    /// <param name="tenantId">The company the request belongs to, or null for a request that belongs to none.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    internal RateLimitAllowanceReader(IEffectiveSettingsProvider settings, IRateLimitPolicy policy, Guid? tenantId, ILogger<RateLimitAllowanceReader> logger)
    {
        _settings = settings;
        _policy = policy;
        _tenantId = tenantId;
        _logger = logger;
    }

    /// <summary>Gets the first setting that could not be used, or null while every one read so far could.</summary>
    internal Result? Refusal { get; private set; }

    /// <summary>Reads a whole number above zero.</summary>
    /// <param name="field">The field.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns>The number, or zero when the setting could not be used.</returns>
    internal Task<int> Positive(RateLimitAllowanceField field, CancellationToken cancellationToken) => Number(field, 1, "a whole number above zero", cancellationToken);

    /// <summary>Reads a whole number, zero or more.</summary>
    /// <param name="field">The field.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns>The number, or zero when the setting could not be used.</returns>
    internal Task<int> NotNegative(RateLimitAllowanceField field, CancellationToken cancellationToken) => Number(field, 0, "a whole number, zero or more", cancellationToken);

    /// <summary>Reads a number of seconds above zero.</summary>
    /// <param name="field">The field.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns>The time, or zero when the setting could not be used.</returns>
    internal async Task<TimeSpan> Seconds(RateLimitAllowanceField field, CancellationToken cancellationToken) => TimeSpan.FromSeconds(await Positive(field, cancellationToken).ConfigureAwait(false));

    /// <summary>Reads a true or false.</summary>
    /// <param name="field">The field.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns>The value, or false when the setting could not be used.</returns>
    internal Task<bool> Flag(RateLimitAllowanceField field, CancellationToken cancellationToken) => Read<bool>(field, cancellationToken);

    /// <summary>Reads the name of an option of a collection and resolves it.</summary>
    /// <typeparam name="T">The collection's option type.</typeparam>
    /// <param name="field">The field.</param>
    /// <param name="lookup">The collection's lookup by name, which answers its not-found option for a name it does not hold.</param>
    /// <param name="notFound">The collection's not-found option.</param>
    /// <param name="cancellationToken">A token that cancels the work.</param>
    /// <returns>The option, or the not-found option when the setting could not be used.</returns>
    internal async Task<T> Named<T>(RateLimitAllowanceField field, Func<string, T> lookup, T notFound, CancellationToken cancellationToken)
        where T : class
    {
        var name = await Read<string>(field, cancellationToken).ConfigureAwait(false);
        if (Refusal is not null)
        {
            return notFound;
        }

        var found = lookup(name);
        if (ReferenceEquals(found, notFound))
        {
            Refuse(field, name, "the name of one of its options");
        }

        return found;
    }

    private async Task<int> Number(RateLimitAllowanceField field, int lowest, string rule, CancellationToken cancellationToken)
    {
        var value = await Read<int>(field, cancellationToken).ConfigureAwait(false);
        if (Refusal is null && value < lowest)
        {
            Refuse(field, value.ToString(CultureInfo.InvariantCulture), rule);
        }

        return value;
    }

    private async Task<T> Read<T>(RateLimitAllowanceField field, CancellationToken cancellationToken)
    {
        if (Refusal is not null)
        {
            return default!;
        }

        var read = await _settings.Read<T>(RateLimitAllowanceFields.SettingName(_policy.Name, field), _tenantId, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
        {
            // The read's own failure or cancel is what refuses the allowance (FDW-8119); no value stands in for it.
            Refusal = read.WithoutValue();
            return default!;
        }

        if (readValue is { } stated && stated.TryGetValue(out var value))
        {
            return value;
        }

        Refusal = Failure.From(RateLimitLog<RateLimitAllowanceReader>.AllowanceSettingUnreadable(_logger, _policy.Name, RateLimitAllowanceFields.SettingName(_policy.Name, field)));
        return default!;
    }

    private void Refuse(RateLimitAllowanceField field, string value, string rule)
        => Refusal = Failure.From(RateLimitLog<RateLimitAllowanceReader>.AllowanceSettingRefused(
            _logger, _policy.Name, RateLimitAllowanceFields.SettingName(_policy.Name, field), value, rule));
}
