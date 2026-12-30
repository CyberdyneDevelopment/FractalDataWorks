using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions.Definitions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>
/// What every definition carries on the wire: its id, code, the level that holds it and whether it locks the code below. A save takes the
/// tenant and organization from the route, never from the body.
/// </summary>
public abstract record ScopedDefinitionPayload : IScopedDefinition
{
    /// <inheritdoc />
    public Guid Id { get; init; }

    /// <inheritdoc />
    public string Code { get; init; } = string.Empty;

    /// <inheritdoc />
    public Guid? TenantId { get; init; }

    /// <inheritdoc />
    public Guid? OrganizationId { get; init; }

    /// <inheritdoc />
    public bool Locked { get; init; }
}
