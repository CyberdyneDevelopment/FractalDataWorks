namespace Fdw.Services.Connections;

/// <summary>A key a host adds to a person's session, with its value.</summary>
/// <param name="Name">The key's name.</param>
/// <param name="Value">The value; empty when there is nothing to say of the person.</param>
public sealed record UserSessionKeyValue(string Name, string Value);
