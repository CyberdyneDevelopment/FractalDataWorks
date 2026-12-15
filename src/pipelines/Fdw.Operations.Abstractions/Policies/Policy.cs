using System;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>A policy as it is read (FDW-9493): its Id, name, type and typed configuration.</summary>
/// <param name="Id">The policy's Id, which every version keeps.</param>
/// <param name="Name">The policy's name.</param>
/// <param name="Type">The policy's type.</param>
/// <param name="Configuration">What the type carries for this policy.</param>
public sealed record Policy(Guid Id, string Name, IPolicyType Type, IPolicyImplementationConfiguration Configuration);
