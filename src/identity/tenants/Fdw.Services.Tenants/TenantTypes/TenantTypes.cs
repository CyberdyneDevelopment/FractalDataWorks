using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Tenants.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Tenants;

/// <summary>The tenant domain and the types a tenant can be of. A package adds a type of its own by referencing this one.</summary>
/// <remarks>Register adds the domain provider and the <see cref="ITenantProvider"/> that answers from it (FDW-9987); each type registers and attaches the provider of its own rows.</remarks>
[ExcludeFromCodeCoverage]
[ServiceTypeCollection(typeof(TenantType), typeof(ITenantType), typeof(TenantTypes), ServiceCategory = "Tenant")]
public partial class TenantTypes : ServiceTypeCollectionBase<TenantType, ITenantType>
{
    /// <summary>The table that holds one row for every tenant, whatever its type.</summary>
    public const string DomainContainer = "Tenants";

    static TenantTypes()
    {
        // Built at start, so a schema that does not hold the fields of a type stops the host and not the first read of a tenant (FDW-8314).
        AttachesAtStart<TenantConfigurationProvider>();
        Requires<TenantStore>(TenantRegistrationLog<ServiceRequirement>.StoreNotRegistered);

        var registerTypes = RegisterFunc;
        Registration((builder, loggerFactory) =>
        {
            var registered = registerTypes(builder, loggerFactory);
            if (!registered.IsSuccess)
                return registered;

            builder.Services.TryAddSingleton<TenantConfigurationProvider>(sp => new TenantConfigurationProvider(
                sp.GetRequiredService<ILogger<TenantConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(),
                sp.GetRequiredService<TenantStore>().Place, DomainContainer));
            builder.Services.TryAddSingleton<ITenantConfigurationProvider>(sp => sp.GetRequiredService<TenantConfigurationProvider>());
            builder.Services.TryAddScoped<ITenantProvider>(sp => new TenantProvider(
                sp.GetRequiredService<ITenantConfigurationProvider>(), sp.GetRequiredService<IConfigurationGatewayProvider>(),
                sp.GetRequiredService<TenantStore>().Tables, sp.GetService<ILogger<TenantProvider>>()));

            TenantRegistrationLog<TenantTypes>.DomainRegistered(loggerFactory?.CreateLogger<TenantTypes>() ?? NullLogger<TenantTypes>.Instance, Options.Length);
            return Result<IHostApplicationBuilder>.Succeeded(builder);
        });
    }
}
