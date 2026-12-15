using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Tests.Steps;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Tests.Configuration;

/// <summary>A domain provider that declares no list search and no description, as a domain whose things have none.</summary>
public sealed class UndescribedMemberConfigurationProvider : DomainConfigurationProviderBase<IPagedMemberConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="UndescribedMemberConfigurationProvider"/> class.</summary>
    /// <param name="gateways">Supplies the gateway onto the store.</param>
    public UndescribedMemberConfigurationProvider(IConfigurationGatewayProvider gateways)
        : base(NullLogger<DomainConfigurationProviderBase<IPagedMemberConfiguration>>.Instance, gateways, MemberPageStore.StoreName, MemberPageStore.SchemaName, MemberPageStore.TableName)
    {
    }
}
