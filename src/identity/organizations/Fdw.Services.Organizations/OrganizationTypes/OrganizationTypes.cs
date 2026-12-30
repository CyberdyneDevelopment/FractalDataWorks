using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Abstractions.Creation;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Organizations.Configuration;
using Fdw.Services.Organizations.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Organizations;

/// <summary>The organization domain and the types an organization can be of. A package adds a type of its own by referencing this one.</summary>
/// <remarks>Register adds the domain provider (FDW-9990) and the default organization a new tenant is made with; each type registers and attaches the provider of its own rows.</remarks>
[ExcludeFromCodeCoverage]
[ServiceTypeCollection(typeof(OrganizationType), typeof(IOrganizationType), typeof(OrganizationTypes), ServiceCategory = "Organization")]
public partial class OrganizationTypes : ServiceTypeCollectionBase<OrganizationType, IOrganizationType>
{
    /// <summary>The table that holds one row for every organization, whatever its type.</summary>
    public const string DomainContainer = "Organization";

    static OrganizationTypes()
    {
        // Built at start, so a schema that does not hold the fields of a type stops the host and not the first read of an organization (FDW-8314).
        AttachesAtStart<OrganizationConfigurationProvider>();
        Requires<OrganizationStore>(OrganizationRegistrationLog<ServiceRequirement>.StoreNotRegistered);

        var registerTypes = RegisterFunc;
        Registration((builder, loggerFactory) =>
        {
            var registered = registerTypes(builder, loggerFactory);
            if (!registered.IsSuccess)
                return registered;

            builder.Services.TryAddSingleton<OrganizationConfigurationProvider>(sp => new OrganizationConfigurationProvider(
                sp.GetRequiredService<ILogger<OrganizationConfigurationProvider>>(), sp.GetRequiredService<IConfigurationGatewayProvider>(),
                sp.GetRequiredService<OrganizationStore>().Place, DomainContainer));
            builder.Services.TryAddSingleton<IOrganizationConfigurationProvider>(sp => sp.GetRequiredService<OrganizationConfigurationProvider>());
            builder.Services.TryAddSingleton<IDomainRecordProvider<OrganizationDomainConfiguration>>(sp => sp.GetRequiredService<OrganizationConfigurationProvider>());

            // Every new tenant is made with its default organization, whichever option writes tenants.
            builder.Services.TryAddEnumerable(ServiceDescriptor.Scoped<ICreatedWith<NewTenant>, DefaultOrganizationOfTenant>());

            OrganizationRegistrationLog<OrganizationTypes>.DomainRegistered(loggerFactory?.CreateLogger<OrganizationTypes>() ?? NullLogger<OrganizationTypes>.Instance, Options.Length);
            return Result<IHostApplicationBuilder>.Succeeded(builder);
        });
    }
}
