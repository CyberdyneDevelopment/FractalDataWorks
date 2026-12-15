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
    public override IGenericResult<DateTimeOffset?> Until(DateTimeOffset from, int? minutes, ILogger logger)
        => minutes is { } stated
            ? GenericResult<DateTimeOffset?>.Success(from.AddMinutes(stated))
            : GenericResult<DateTimeOffset?>.Failure(
                OperationsResultCodes.ByName("PolicyConfigurationInvalid"), logger, ResultDetails.Create().With("Kind", Name).With("Reason", "it states no minutes"));
}
