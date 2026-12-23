using System;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>A thing a scope scenario made (FDW-10001).</summary>
/// <param name="Kind">Its kind, with the routes it is asked for under.</param>
/// <param name="Name">Its name.</param>
/// <param name="Id">Its identity, as its own route answers it.</param>
internal sealed record ScopedThing(ScopedKind Kind, string Name, Guid Id);
