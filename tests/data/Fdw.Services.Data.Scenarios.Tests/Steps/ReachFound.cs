namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>What the server held for the setting <c>DescriptionSearchReach</c> before a scenario set one: the record as it was, so the cleanup puts back that and nothing else.</summary>
/// <param name="Exists">Whether the host held a record of the setting. A record cannot be deleted, so one a scenario made stays; the cleanup then leaves it at the value the run owner states the host registers.</param>
/// <param name="Value">The value the record held; null when it held none.</param>
/// <param name="IsActive">Whether the record was active; the settings reader skips a record that is not.</param>
internal sealed record ReachFound(bool Exists, string? Value, bool IsActive);
