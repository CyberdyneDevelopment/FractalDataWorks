using System;
using System.Globalization;
using Fdw.Results;
using Fdw.Services.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Settings;

/// <summary>
/// Forms the address of an e-mail server so that <see cref="Fdw.Services.Outbound.IOutboundAddressPolicy"/> can judge it (FDW-9245).
/// </summary>
/// <remarks>
/// An e-mail server is reached by host and port, not by an http address. The platform administrator lists it in
/// <c>AllowedOutboundAddresses</c> as <c>smtp://host:port</c>, the same entry shape as every other address, so there is one list and one check.
/// </remarks>
public static class SmtpAddresses
{
    /// <summary>The scheme an e-mail server's entry in <c>AllowedOutboundAddresses</c> and its address carry.</summary>
    public const string Scheme = "smtp";

    /// <summary>Forms the address of the e-mail server at <paramref name="host"/> and <paramref name="port"/>.</summary>
    /// <param name="host">The host the channel states.</param>
    /// <param name="port">The port the channel states.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>The address <c>smtp://host:port</c>, or the coded <c>OutboundAddressNotAllowed</c> failure when the host and port do not form an address: a host that is not an address is not one the list can allow.</returns>
    [ReturnsResultCodes(20190)]
    public static Result<Uri> Of(string? host, int port, ILogger logger)
    {
        var text = string.Concat(Scheme, "://", host, ":", port.ToString(CultureInfo.InvariantCulture));
        if (!string.IsNullOrWhiteSpace(host) && port is >= 1 and <= 65535 && Uri.TryCreate(text, UriKind.Absolute, out var address) && address.Host.Length > 0)
            return Result<Uri>.Succeeded(address);

        return Failure.From(
            ServicesResultCodes.ByName("OutboundAddressNotAllowed"), logger,
            ResultDetails.Create("address", string.Concat(Scheme, ":// (host and port do not form an address)"), "setting", SettingDefinitions.AllowedOutboundAddresses));
    }
}
