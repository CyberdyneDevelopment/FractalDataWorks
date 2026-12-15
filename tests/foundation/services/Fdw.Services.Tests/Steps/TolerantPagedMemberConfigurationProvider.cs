using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;

namespace Fdw.Services.Tests.Steps;

/// <summary>The paged test provider of a domain that declares its lists leave out a member nothing is attached under (FDW-8360).</summary>
public sealed class TolerantPagedMemberConfigurationProvider : PagedMemberConfigurationProvider, IConfigurationListLeavesOutUnattached
{
    public TolerantPagedMemberConfigurationProvider(IConfigurationGatewayProvider gateways, IDescriptionQueries descriptions)
        : base(gateways, descriptions)
    {
    }
}
