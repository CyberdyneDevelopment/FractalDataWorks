using System;
using Fdw.Collections;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>How long a PauseSchedule policy pauses its schedule (FDW-9493).</summary>
[ReturnsResultCodeRange(20000, 29999)]
[ReturnsResultCodeRange(90000, 99999)]
public interface IPauseKind : ITypeOption<int, IPauseKind>
{
    /// <summary>Gets whether the policy keeps a pause in ops.PolicyHold when its rule fires.</summary>
    bool KeepsHold { get; }

    /// <summary>Gets whether the policy states its minutes; a policy of any other kind states none.</summary>
    bool TakesMinutes { get; }

    /// <summary>When the pause kept from <paramref name="from"/> ends by itself.</summary>
    /// <param name="from">When the rule fired.</param>
    /// <param name="minutes">The minutes the policy states, for a kind that takes them.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <returns>The end, or null when a person ends it; a failure (<c>PolicyConfigurationInvalid</c>) when the kind takes minutes and none is stated.</returns>
    Result<DateTimeOffset?> Until(DateTimeOffset from, int? minutes, ILogger logger);
}
