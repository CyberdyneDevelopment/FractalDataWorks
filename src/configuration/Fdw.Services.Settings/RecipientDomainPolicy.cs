using System;
using System.Buffers;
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
/// Decides whether the host may send a message to a recipient a caller stated, from the platform administrator's list of domains (FDW-9245).
/// </summary>
/// <remarks>
/// The list is the server setting <see cref="SettingDefinitions.AllowedRecipientDomains"/>, read at the server tier only (no tenant or role is
/// asked). It has no default: while it is not set, or lists nothing, no recipient is allowed. The list is read whole: an entry that is not a
/// domain refuses every recipient with <c>RecipientDomainListMalformed</c>. A recipient is allowed when its domain equals a listed domain,
/// ignoring case; a subdomain of a listed domain is not that domain.
/// </remarks>
public sealed class RecipientDomainPolicy : IRecipientDomainPolicy
{
    // The characters that end a recipient being one address: white space and the separators of a list of addresses or a display name.
    private static readonly SearchValues<char> NotInOneAddress = SearchValues.Create(" \t\r\n,;<>");

    private readonly ILogger<RecipientDomainPolicy> _logger;
    private readonly IEffectiveSettingsProvider _settings;

    /// <summary>Initializes a new instance of the <see cref="RecipientDomainPolicy"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="settings">Reads the server setting.</param>
    public RecipientDomainPolicy(ILogger<RecipientDomainPolicy> logger, IEffectiveSettingsProvider settings)
    {
        _logger = logger ?? NullLogger<RecipientDomainPolicy>.Instance;
        _settings = settings;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Check(string recipient, CancellationToken cancellationToken = default)
    {
        var at = recipient.AsSpan().LastIndexOf('@');
        if (at <= 0 || at == recipient.Length - 1 || recipient.AsSpan().IndexOfAny(NotInOneAddress) >= 0)
            return Failure.From(ServicesResultCodes.ByName("RecipientAddressMalformed"), _logger);

        var read = await _settings.Read<string>(SettingDefinitions.AllowedRecipientDomains, null, null, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.IsCancelled)
            return read.WithoutValue();

        var domain = recipient[(at + 1)..];
        if (!read.HasSucceeded(out var statedValue) || statedValue is not { } stated || !stated.TryGetValue(out var list))
            return NotAllowed(domain);

        var position = 0;
        var listed = false;
        foreach (var raw in list.Split(','))
        {
            var entry = raw.Trim();
            if (entry.Length == 0)
                continue;

            position++;
            if (!IsDomain(entry))
            {
                return Failure.From(
                    ServicesResultCodes.ByName("RecipientDomainListMalformed"), _logger,
                    ResultDetails.Create("position", position.ToString(CultureInfo.InvariantCulture), "setting", SettingDefinitions.AllowedRecipientDomains));
            }

            if (string.Equals(entry, domain, StringComparison.OrdinalIgnoreCase))
                listed = true;
        }

        if (!listed)
            return NotAllowed(domain);

        RecipientDomainLog<RecipientDomainPolicy>.Allowed(_logger, domain, SettingDefinitions.AllowedRecipientDomains);
        return Result.Succeeded();
    }

    [ReturnsResultCodes(20193)]
    private Result NotAllowed(string domain)
        => Failure.From(
            ServicesResultCodes.ByName("RecipientDomainNotAllowed"), _logger,
            ResultDetails.Create("domain", domain, "setting", SettingDefinitions.AllowedRecipientDomains));

    // A domain name: letters, digits, hyphens and dots, with no empty label, no label that starts or ends with a hyphen and at least one dot.
    private static bool IsDomain(string entry)
    {
        if (!entry.Contains('.', StringComparison.Ordinal))
            return false;

        foreach (var label in entry.Split('.'))
        {
            if (label.Length == 0 || label[0] == '-' || label[^1] == '-')
                return false;

            foreach (var character in label)
            {
                if (!char.IsAsciiLetterOrDigit(character) && character != '-')
                    return false;
            }
        }

        return true;
    }
}
