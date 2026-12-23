using System;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The one data set, connection or pipeline a scope scenario made (FDW-10001), so later steps ask for it and the hook removes it.</summary>
internal sealed class ScopedThingState
{
    /// <summary>What the scenario made last; null until it made something.</summary>
    internal ScopedThing? Made { get; set; }

    /// <summary>The thing the scenario works with.</summary>
    internal ScopedThing Thing => Made ?? throw new InvalidOperationException("The scenario asks for its thing before it made one.");
}
