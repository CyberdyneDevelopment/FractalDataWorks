using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Tenants.Configuration;
using Fdw.Services.Tenants.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Tenants;

/// <summary>A tenant type whose rows are <typeparamref name="TConfiguration"/>.</summary>
/// <typeparam name="TConfiguration">The record a tenant of this type is saved as.</typeparam>
/// <remarks>The type itself sets its Register and Initialize phases, to <see cref="RegisterRows"/> and <see cref="AttachRows"/> when it needs nothing more.</remarks>
public abstract class StoredTenantType<TConfiguration> : TenantType
    where TConfiguration : class, ITenantImplementationConfiguration, new()
{
    /// <inheritdoc cref="TenantType(string, string, string, string, bool, bool)"/>
    protected StoredTenantType(string name, string displayName, string description, string defaultContainerName, bool isSelectable, bool isPermanent)
        : base(name, displayName, description, defaultContainerName, isSelectable, isPermanent)
    {
    }

    private protected StoredTenantType(
        string name, string displayName, string description, string defaultContainerName, bool isSelectable, bool isPermanent, bool isGlobal)
        : base(name, displayName, description, defaultContainerName, isSelectable, isPermanent, isGlobal)
    {
    }

    /// <inheritdoc/>
    public override ITenantImplementationConfiguration NewRecord() => new TConfiguration();

    /// <summary>Registers the provider of this type's rows.</summary>
    /// <param name="builder">The host builder.</param>
    /// <returns>The builder.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected Result<IHostApplicationBuilder> RegisterRows(IHostApplicationBuilder builder)
    {
        builder.Services.TryAddSingleton<TenantImplementationConfigurationProvider<TConfiguration>>(sp => new TenantImplementationConfigurationProvider<TConfiguration>(
            sp.GetRequiredService<ILogger<TenantImplementationConfigurationProvider<TConfiguration>>>(),
            sp.GetRequiredService<IConfigurationGatewayProvider>(), sp.GetRequiredService<TenantStore>().Place, Container));
        return Result<IHostApplicationBuilder>.Succeeded(builder);
    }

    /// <summary>Attaches the provider of this type's rows to the tenant domain under the type's name.</summary>
    /// <param name="host">The built host.</param>
    /// <param name="loggerFactory">The logger factory of the phase, when the host has one.</param>
    /// <returns>The host, or the refused attach that stops it.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected Result<IHost> AttachRows(IHost host, ILoggerFactory? loggerFactory)
    {
        var attached = host.Services.GetRequiredService<TenantConfigurationProvider>()
            .Register(Name, host.Services.GetRequiredService<TenantImplementationConfigurationProvider<TConfiguration>>());
        if (!attached.IsSuccess)
            return attached.PassUp<IHost>();

        TenantRegistrationLog<TenantTypes>.TypeAttached(loggerFactory?.CreateLogger<TenantTypes>() ?? NullLogger<TenantTypes>.Instance, Name, Container);
        return Result<IHost>.Succeeded(host);
    }
}
