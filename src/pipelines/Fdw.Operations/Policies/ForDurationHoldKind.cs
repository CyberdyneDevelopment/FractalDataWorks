using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>Refuses new runs for the minutes the policy states, from the time the rule fired.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(HoldKinds), "ForDuration")]
public sealed class ForDurationHoldKind : HoldKindBase
{
    /// <summary>Initializes a new instance of the <see cref="ForDurationHoldKind"/> class.</summary>
    public ForDurationHoldKind()
        : base("ForDuration", "Refuses new runs for the minutes the policy states, from the time the rule fired.", keepsHold: true, takesMinutes: true)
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
