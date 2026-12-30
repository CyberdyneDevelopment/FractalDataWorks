using System;
using Fdw.Services.Notifications.Abstractions;

namespace Fdw.Services.Notifications.Tests.Services;

/// <summary>A notification configuration with one init-only setting and one with a setter (NotificationSettingsInitOnlyTests, FDW-8590).</summary>
public sealed class InitOnlyNotificationConfiguration : INotificationImplementationConfiguration
{
    /// <summary>Gets or sets the Id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the domain.</summary>
    public string Domain { get; set; } = string.Empty;

    /// <summary>Gets or sets the implementation.</summary>
    public string Implementation { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the notification is enabled.</summary>
    public bool IsEnabled { get; set; }

    /// <summary>Gets or sets the secret manager's name.</summary>
    public string? SecretManagerName { get; set; }

    /// <summary>Gets or sets the secret's key.</summary>
    public string? SecretKeyName { get; set; }

    /// <summary>Gets or sets the administrator who stated the secret reference.</summary>
    public Guid? SecretReferenceStatedBy { get; set; }

    /// <summary>Gets or sets the description.</summary>
    public string? Description { get; set; }

    /// <summary>Gets the setting that is init-only, which a mapper cannot set.</summary>
    public string Channel { get; init; } = string.Empty;

    /// <summary>Gets or sets the setting that has a setter.</summary>
    public string Severity { get; set; } = string.Empty;
}
