namespace Fdw.Services.DataTests;

/// <summary>A step of a saved suite that no keyword reads.</summary>
/// <param name="Scenario">The scenario the step is in.</param>
/// <param name="Line">The line of the feature text the step is written on, counted from 1.</param>
/// <param name="Text">The step's text.</param>
/// <param name="Reason">Why no keyword reads it.</param>
public sealed record DataTestUndefinedStep(string Scenario, long Line, string Text, string Reason);
