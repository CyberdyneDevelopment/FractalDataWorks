using System;
using System.Collections.Generic;
using Fdw.Results;
using Fdw.Services.Settings.Configuration;

namespace Fdw.Services.Settings.Tests.Steps;

/// <summary>What one scenario of UnrecordedContainersSetting.feature holds between its steps (FDW-7988).</summary>
internal sealed class UnrecordedContainersSettingScenario
{
    /// <summary>Gets or sets the platform's value row of the setting; null when the platform holds none.</summary>
    public ServerSettingImplementationConfiguration? Platform { get; set; }

    /// <summary>Gets or sets a value indicating whether the platform holds the setting's record without its value row.</summary>
    public bool RecordWithoutRow { get; set; }

    /// <summary>Gets or sets a value indicating whether the platform's settings cannot be read.</summary>
    public bool PlatformUnreadable { get; set; }

    /// <summary>Gets the tenants' rows; null when they cannot be read.</summary>
    public List<ITenantSettingImplementationConfiguration>? Tenants { get; set; } = [];

    /// <summary>Gets the tenants of the scenario by the letter the steps give them.</summary>
    public Dictionary<string, Guid> TenantIds { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets what the policy answered.</summary>
    public IGenericResult<bool>? Answer { get; set; }

    /// <summary>Gets or sets a value indicating whether the scenario changed the declared value, which is put back after it.</summary>
    public bool HostDeclared { get; set; }

    /// <summary>The tenant a letter stands for in this scenario.</summary>
    /// <param name="letter">The letter.</param>
    /// <returns>The tenant's id.</returns>
    public Guid Tenant(string letter)
    {
        if (!TenantIds.TryGetValue(letter, out var id))
        {
            id = Guid.NewGuid();
            TenantIds[letter] = id;
        }

        return id;
    }
}
