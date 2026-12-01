using System.Collections.Generic;
using Fdw.Configuration;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Tests.Steps;

/// <summary>A domain provider that declares what its list searches, as a real one does: the member's name and its own description.</summary>
public sealed class PagedMemberConfigurationProvider
    : DomainConfigurationProviderBase<IPagedMemberConfiguration>,
      IConfigurationOwnText<IPagedMemberConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="PagedMemberConfigurationProvider"/> class.</summary>
    /// <param name="gateways">Supplies the gateway onto the store.</param>
    /// <param name="descriptions">The description query parts.</param>
    public PagedMemberConfigurationProvider(IConfigurationGatewayProvider gateways, IDescriptionQueries descriptions)
        : base(NullLogger<DomainConfigurationProviderBase<IPagedMemberConfiguration>>.Instance, gateways, MemberPageStore.StoreName, MemberPageStore.SchemaName, MemberPageStore.TableName)
    {
        Descriptions = descriptions;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(DomainConfiguration.Name)];

    /// <inheritdoc />
    public string DescriptionType => "PagedMember";

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions { get; }

    /// <inheritdoc />
    public void SetOwnText(IPagedMemberConfiguration record, string text) => record.Description = text;
}
