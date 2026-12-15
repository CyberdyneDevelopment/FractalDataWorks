namespace Fdw.Services.Data.Endpoints.Tests.Bindings;

/// <summary>What a route answered a caller (FDW-8486).</summary>
/// <param name="Status">The HTTP status.</param>
/// <param name="Code">The result code in the body.</param>
public sealed record OwnedWorkspaceAnswer(int Status, string Code);
