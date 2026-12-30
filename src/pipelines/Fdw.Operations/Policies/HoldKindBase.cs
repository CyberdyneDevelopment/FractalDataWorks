using System;
using Fdw.Collections;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>Base class for the options of <see cref="HoldKinds"/> (FDW-9493), using the CRTP pattern.</summary>
public abstract class HoldKindBase : TypeOptionBase<HoldKindBase>, IHoldKind
{
    /// <summary>Initializes a new instance of the <see cref="HoldKindBase"/> class.</summary>
    /// <param name="name">The option name, as the policy's configuration states it.</param>
    /// <param name="description">What the kind does, as the console shows it.</param>
    /// <param name="keepsHold">Whether the policy keeps a hold in ops.PolicyHold when its rule fires.</param>
    /// <param name="takesMinutes">Whether the policy states its minutes.</param>
    protected HoldKindBase(string name, string description, bool keepsHold, bool takesMinutes)
        : base(name, name, description, "HoldKinds")
    {
        KeepsHold = keepsHold;
        TakesMinutes = takesMinutes;
    }

    /// <inheritdoc/>
    public bool KeepsHold { get; }

    /// <inheritdoc/>
    public bool TakesMinutes { get; }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public virtual Result<DateTimeOffset?> Until(DateTimeOffset from, int? minutes, ILogger logger) => Result<DateTimeOffset?>.NoValue();
}
