using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Apps.Configuration;

/// <summary>A service an app is made of. Taking the row out of the app does nothing to the service itself.</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "App")]
public sealed partial class AppServiceConfiguration : IGenericConfiguration
{
    /// <summary>Gets or sets the row's id.</summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Gets or sets the service's name: an option of <see cref="AppServices"/>.</summary>
    public string ServiceName { get; set; } = string.Empty;

    /// <summary>Gets or sets where the service comes in the app, from 0.</summary>
    public int Ordinal { get; set; }
}
