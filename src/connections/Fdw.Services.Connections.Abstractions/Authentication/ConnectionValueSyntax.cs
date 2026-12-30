using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Results.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Abstractions.Authentication;

/// <summary>
/// Says whether a value a connection states as a name (a user name, a client id) is plain text.
/// </summary>
/// <remarks>
/// A connection string is built through the provider's builder with typed properties, which quote every value, so no value changes how the string is read.
/// A name is held to the stricter rule here as well: one that carries a separator, a quote or a control character is refused when the connection is
/// saved, with a failure that names the property and never repeats the value. A password is never held to it, because a password may carry those
/// characters and the builder quotes it.
/// </remarks>
public static class ConnectionValueSyntax
{
    /// <summary>Gets a value indicating whether <paramref name="value"/> carries a character a connection string reads as syntax.</summary>
    /// <param name="value">The value a connection states.</param>
    /// <returns><see langword="true"/> when the value holds a separator, an equals sign, a quote or a control character.</returns>
    public static bool IsPlainName(string? value)
        => string.IsNullOrEmpty(value) || !value!.Any(character => character is ';' or '=' or '"' or '\'' || char.IsControl(character));

    /// <summary>Refuses the named property when its value is not plain text.</summary>
    /// <param name="values">The connection's authentication properties.</param>
    /// <param name="property">The property that holds a name.</param>
    /// <param name="code">The result code of the kind's authentication validation failure.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>Success, or a failure under <paramref name="code"/> that names <paramref name="property"/> and not its value.</returns>
    [ReturnsResultCodes]
    [ReturnsCodesOfArgument(nameof(code))]
    public static Result RefuseUnlessPlainName(IReadOnlyDictionary<string, string?> values, string property, IResultCode code, ILogger logger)
        => values.TryGetValue(property, out var value) && !IsPlainName(value)
            ? Failure.From(
                code, logger,
                ResultDetails.Create("ValidationErrors", $"{property} must be plain text: it may not carry a separator, an equals sign, a quote or a control character"))
            : Result.Succeeded();
}
