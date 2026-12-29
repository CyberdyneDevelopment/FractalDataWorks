using System;
using System.Collections.Generic;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>What a scenario about a new tenant made and saw.</summary>
internal sealed class NewTenantState
{
    private string? _token;
    private Guid? _administrator;
    private Guid? _organization;
    private Guid? _second;
    private IReadOnlyList<string>? _globalRoles;

    internal string Name { get; } = $"scenario-tenant-{Guid.NewGuid():N}";

    /// <summary>Gets or sets the username of the tenant's first administrator; none until the person is asked for.</summary>
    internal string? Username { get; set; }

    /// <summary>Gets or sets the id of the tenant's first administrator.</summary>
    internal Guid Administrator
    {
        get => _administrator ?? throw new InvalidOperationException("The scenario uses the first administrator before it makes one.");
        set => _administrator = value;
    }

    /// <summary>Gets or sets the tenant's id; none until it is made.</summary>
    internal Guid? TenantId { get; set; }

    internal string Token
    {
        get => _token ?? throw new InvalidOperationException("The scenario acts in the new tenant before it makes one.");
        set => _token = value;
    }

    internal Guid Organization
    {
        get => _organization ?? throw new InvalidOperationException("The scenario uses the new tenant's organization before it reads it.");
        set => _organization = value;
    }

    internal Guid Second
    {
        get => _second ?? throw new InvalidOperationException("The scenario uses the second organization before it makes one.");
        set => _second = value;
    }

    /// <summary>Gets or sets the roles of the global tenant's default organization, as text: the name with the permissions.</summary>
    internal IReadOnlyList<string> GlobalRoles
    {
        get => _globalRoles ?? throw new InvalidOperationException("The scenario compares roles before it reads the global tenant's.");
        set => _globalRoles = value;
    }
}
