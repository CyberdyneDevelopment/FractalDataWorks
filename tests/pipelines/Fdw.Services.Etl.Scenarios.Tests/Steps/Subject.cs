using System;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>A pipeline or a component as the subject of evaluations: its kind, the name an alert carries and the id an evaluation is attached by.</summary>
internal sealed record Subject(string Kind, string Name, Guid Id);
