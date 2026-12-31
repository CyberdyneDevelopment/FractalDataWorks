using System;
using System.Collections.Generic;
using Fdw.Messages;
using Fdw.Results;

namespace Fdw.Services.Authentication.Flow;

/// <summary>
/// The authorities that could not be read while a yes-or-no question was asked of several flows or steps.
/// </summary>
internal sealed class UnreadableAuthorities
{
    private readonly List<Result> _refusals = [];

    /// <summary>Adds an authority that could not be read.</summary>
    /// <param name="refusal">The failure of its read.</param>
    public void Add(Result refusal) => _refusals.Add(refusal);

    /// <summary>The answer when nothing said yes.</summary>
    /// <returns>No, or every failure when an authority could not be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result<bool> No() => _refusals.Count switch
    {
        0 => Result<bool>.Succeeded(false),
        1 => _refusals[0].PassUp<bool>(),
        _ => Failure.Combine(_refusals),
    };

    /// <summary>Ends the failures when something said yes.</summary>
    /// <param name="log">Logs the reason of one failure.</param>
    public void End(Func<IGenericMessage, IGenericMessage> log)
    {
        // Another flow or step said yes, so these decide nothing.
        foreach (var refusal in _refusals)
            refusal.LogAndEnd(log);
    }
}
