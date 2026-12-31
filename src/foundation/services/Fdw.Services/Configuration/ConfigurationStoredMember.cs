using System;

namespace Fdw.Services.Configuration;

/// <summary>A member as its domain row holds it.</summary>
/// <param name="Id">The member's durable id.</param>
/// <param name="Name">The stored name.</param>
/// <param name="Implementation">The stored implementation.</param>
public sealed record ConfigurationStoredMember(Guid Id, string Name, string? Implementation);
