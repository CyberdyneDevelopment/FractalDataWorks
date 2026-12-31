using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>Pauses the schedule for the minutes the policy states; the scheduler fires it again after them.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PauseKinds), "ForDuration")]
public sealed class ForDurationPauseKind : PauseKindBase
{
    /// <summary>Initializes a new instance of the <see cref="ForDurationPauseKind"/> class.</summary>
    public ForDurationPauseKind()
        : base("ForDuration", "Pauses the schedule for the minutes the policy states; the scheduler fires it again after them.", keepsHold: true, takesMinutes: true)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(20024)]
    public override Result<DateTimeOffset?> Until(DateTimeOffset from, int? minutes, ILogger logger)
        => minutes is { } stated
            ? Result<DateTimeOffset?>.Succeeded(from.AddMinutes(stated))
            : Failure.From(
                OperationsResultCodes.ByName("PolicyConfigurationInvalid"), logger, ResultDetails.Create().With("Kind", Name).With("Reason", "it states no minutes"));
}
