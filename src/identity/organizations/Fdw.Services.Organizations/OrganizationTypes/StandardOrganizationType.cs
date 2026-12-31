using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Results;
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

/// <summary>The type of organization every tenant has.</summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(OrganizationTypes), "Organization")]
public sealed class StandardOrganizationType : OrganizationType
{
    /// <summary>Initializes a new instance of the <see cref="StandardOrganizationType"/> class.</summary>
    public StandardOrganizationType()
        : base("Organization", "Organization", "An organization of a tenant.", "OrganizationConfiguration")
    {
        Registration((builder, _) =>
        {
            builder.Services.TryAddSingleton<IOrganizationImplementationConfigurationProvider>(sp => new OrganizationImplementationConfigurationProvider(
                sp.GetRequiredService<ILogger<OrganizationImplementationConfigurationProvider>>(),
                sp.GetRequiredService<IConfigurationGatewayProvider>(), sp.GetRequiredService<OrganizationStore>().Place, Container));
            return Result<IHostApplicationBuilder>.Succeeded(builder);
        });

        Initialization((host, loggerFactory) =>
        {
            var attached = host.Services.GetRequiredService<OrganizationConfigurationProvider>()
                .Register(Name, host.Services.GetRequiredService<IOrganizationImplementationConfigurationProvider>());
            if (!attached.IsSuccess)
                return attached.PassUp<IHost>();

            OrganizationRegistrationLog<OrganizationTypes>.TypeAttached(loggerFactory?.CreateLogger<OrganizationTypes>() ?? NullLogger<OrganizationTypes>.Instance, Name, Container);
            return Result<IHost>.Succeeded(host);
        });
    }

    /// <inheritdoc/>
    public override IOrganizationImplementationConfiguration NewRecord() => new OrganizationImplementationConfiguration();
}
