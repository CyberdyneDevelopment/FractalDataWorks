using System;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>A record of run history.</summary>
/// <param name="Id">The record's id.</param>
/// <param name="Name">The record's name.</param>
/// <param name="State">The state of the record.</param>
/// <param name="TriggerSource">What started it.</param>
/// <param name="HasEnded">Whether it has an end time.</param>
/// <param name="ResultMessage">The reason it ended with.</param>
internal sealed record ExecutionRecord(Guid Id, string Name, string State, string? TriggerSource, bool HasEnded, string? ResultMessage);
