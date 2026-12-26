using System;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>What a scenario about a connection that serves a purpose made (FDW-10801).</summary>
internal sealed class PurposedConnectionState
{
    /// <summary>Gets or sets the data store's name, once the scenario has asked for it to be made.</summary>
    internal string? Store { get; set; }

    /// <summary>Gets or sets the connection the scenario granted, and the tenant it is granted to.</summary>
    internal (string Connection, Guid Tenant)? Granted { get; set; }

    /// <summary>Gets the data store's name, which a step after its creation requires.</summary>
    internal string Made => Store ?? throw new InvalidOperationException("The scenario uses the data store before it made one.");
}
