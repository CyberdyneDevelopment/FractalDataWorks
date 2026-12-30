namespace Fdw.Commands.Data.Abstractions;

/// <summary>One thing a maintenance command did (FDW-10372).</summary>
/// <param name="Target">The index, table, database or server it was done to.</param>
/// <param name="Action">What was done, for example <c>Rebuild</c>.</param>
public sealed record MaintenanceAction(string Target, string Action);
