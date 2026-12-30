using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Outbound;
using Fdw.Services.Results;
using Fdw.Services.Settings.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Settings;

/// <summary>
/// Allows an address only when the platform administrator's server setting lists its scheme, host and port (FDW-9221), or lists <c>*</c> (FDW-9896).
/// </summary>
/// <remarks>
/// The list is the server setting <see cref="SettingDefinitions.AllowedOutboundAddresses"/>, read at the server tier only (no tenant or role is
/// passed, so no override is read) and written only by a platform administrator. A setting that is not stated, or that lists nothing, allows no
/// address. The entry <c>*</c> allows every address. Every other entry is compared by scheme, host and port; none states a range, and an entry that is
/// not an address refuses every address, <c>*</c> listed or not.
/// </remarks>
public sealed class OutboundAddressPolicy : IOutboundAddressPolicy
{
    private const string AnyAddressEntry = "*";

    private readonly ILogger<OutboundAddressPolicy> _logger;
    private readonly IEffectiveSettingsProvider _settings;

    /// <summary>Initializes a new instance of the <see cref="OutboundAddressPolicy"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="settings">The settings the list is read from.</param>
    public OutboundAddressPolicy(ILogger<OutboundAddressPolicy> logger, IEffectiveSettingsProvider settings)
    {
        _logger = logger ?? NullLogger<OutboundAddressPolicy>.Instance;
        _settings = settings;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Check(Uri address, CancellationToken cancellationToken = default)
    {
        var read = await _settings.Read<string>(SettingDefinitions.AllowedOutboundAddresses, null, null, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.IsCancelled)
            return read.WithoutValue();

        var host = address.Host.Trim('[', ']');
        if (!read.HasSucceeded(out var statedValue) || statedValue is not { } stated || !stated.TryGetValue(out var list))
            return NotAllowed(address, host);

        var position = 0;
        var listed = false;
        foreach (var raw in list.Split(','))
        {
            var entry = raw.Trim();
            if (entry.Length == 0)
                continue;

            position++;
            if (string.Equals(entry, AnyAddressEntry, StringComparison.Ordinal))
            {
                listed = true;
                continue;
            }

            if (!TryRead(entry, out var entryScheme, out var entryHost, out var entryPort))
            {
                return Failure.From(
                    ServicesResultCodes.ByName("OutboundAddressListMalformed"), _logger,
                    ResultDetails.Create("position", position.ToString(CultureInfo.InvariantCulture), "setting", SettingDefinitions.AllowedOutboundAddresses));
            }

            if (string.Equals(entryScheme, address.Scheme, StringComparison.OrdinalIgnoreCase)
                && string.Equals(entryHost, host, StringComparison.OrdinalIgnoreCase)
                && entryPort == address.Port)
            {
                listed = true;
            }
        }

        if (!listed)
            return NotAllowed(address, host);

        OutboundAddressLog<OutboundAddressPolicy>.Allowed(_logger, Describe(address, host), SettingDefinitions.AllowedOutboundAddresses);
        return Result.Succeeded();
    }

    [ReturnsResultCodes(20190)]
    private Result NotAllowed(Uri address, string host)
        => Failure.From(
            ServicesResultCodes.ByName("OutboundAddressNotAllowed"), _logger,
            ResultDetails.Create("address", Describe(address, host), "setting", SettingDefinitions.AllowedOutboundAddresses));

    /// <inheritdoc />
    [ReturnsResultCodes(20191)]
    public Result CheckBound(Uri connectionAddress, Uri requested)
    {
        var connectionHost = connectionAddress.Host.Trim('[', ']');
        var requestedHost = requested.Host.Trim('[', ']');
        if (string.Equals(connectionAddress.Scheme, requested.Scheme, StringComparison.OrdinalIgnoreCase)
            && string.Equals(connectionHost, requestedHost, StringComparison.OrdinalIgnoreCase)
            && connectionAddress.Port == requested.Port)
        {
            return Result.Succeeded();
        }

        return Failure.From(
            ServicesResultCodes.ByName("RequestLeavesConnectionAddress"), _logger,
            ResultDetails.Create("requested", Describe(requested, requestedHost), "connection", Describe(connectionAddress, connectionHost)));
    }

    // The address without user information, a path or a query: what is compared, and all a refusal says of it.
    private static string Describe(Uri address, string host)
        => string.Concat(address.Scheme, "://", host, ":", address.Port.ToString(CultureInfo.InvariantCulture));

    // scheme://host:port with a stated port and a scheme that is a name (http, https, smtp ...); an IPv6 host is written in brackets. Nothing else is an entry.
    private static bool TryRead(string entry, out string scheme, out string host, out int port)
    {
        scheme = string.Empty;
        host = string.Empty;
        port = 0;

        var separator = entry.IndexOf("://", StringComparison.Ordinal);
        if (separator <= 0)
            return false;

        scheme = entry[..separator];
        if (!Uri.CheckSchemeName(scheme))
            return false;

        var authority = entry[(separator + 3)..];
        if (authority.AsSpan().IndexOfAny("/?#@ ") >= 0)
            return false;

        var colon = authority.AsSpan().LastIndexOf(':');
        if (colon <= 0 || colon == authority.Length - 1)
            return false;

        host = authority[..colon].Trim('[', ']');
        return host.Length > 0
            && int.TryParse(authority[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out port)
            && port is >= 1 and <= 65535;
    }
}
