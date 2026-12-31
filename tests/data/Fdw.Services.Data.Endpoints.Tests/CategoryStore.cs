using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// FDW-7096: the category tree the category endpoints read, as a strict stand-in of <see cref="ICategoryConfigurationProvider"/> that answers real
/// results: one top-level DataSet category, <see cref="Name"/>, read back as its tree, its stored configuration and its save. A test makes one of
/// those answer a cancel and checks what the endpoint answers.
/// </summary>
internal sealed class CategoryStore
{
    /// <summary>The name of the one category the store holds.</summary>
    public const string Name = "finance";

    /// <summary>The id of the one category the store holds.</summary>
    public static readonly Guid Id = Guid.Parse("c0c0c0c0-0000-0000-0000-0000000000f1");

    private static readonly Guid Tenant = Guid.Parse("c0c0c0c0-0000-0000-0000-0000000000a1");

    private int _treeReads;

    /// <summary>Initializes a new instance of the <see cref="CategoryStore"/> class.</summary>
    public CategoryStore()
    {
        Provider = new Mock<ICategoryConfigurationProvider>(MockBehavior.Strict);
        Provider
            .Setup(p => p.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DomainQuery query, CancellationToken _) =>
                ++_treeReads == CancelledTreeRead
                    ? Cancels.Of<ConfigurationPage<CategoryDomainConfiguration>>()
                    : Result<ConfigurationPage<CategoryDomainConfiguration>>.Succeeded(new ConfigurationPage<CategoryDomainConfiguration>(query.Skip, query.Take, false, _ => Rows())));
        Provider
            .Setup(p => p.Get(Name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => StoredRead ?? Result<ICategoryImplementationConfiguration>.Succeeded(Stored()));
        Provider
            .Setup(p => p.Update(
                It.IsAny<ICategoryImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                Saves++;
                return Save ?? Result.Succeeded();
            });
    }

    /// <summary>Gets the strict stand-in the endpoint is given.</summary>
    public Mock<ICategoryConfigurationProvider> Provider { get; }

    /// <summary>Gets or sets which read of the tree, counting from 1, answers a cancel; none when no read does.</summary>
    public int? CancelledTreeRead { get; set; }

    /// <summary>Gets or sets what the read of the stored category answers in place of the category.</summary>
    public Result<ICategoryImplementationConfiguration>? StoredRead { get; set; }

    /// <summary>Gets or sets what the save answers in place of a success.</summary>
    public Result? Save { get; set; }

    /// <summary>Gets how many saves were asked for.</summary>
    public int Saves { get; private set; }

    /// <summary>The update request for the one category: a new display name, the same type, no parent.</summary>
    public static CategoryPayload Rename() => new()
    {
        Name = Name,
        Type = DataSetCategoryConfiguration.ImplementationName,
        DisplayName = "Finance and accounts",
    };

    private static DataSetCategoryConfiguration Stored() => new()
    {
        Id = Id,
        Name = Name,
        Domain = CategoryDomainConfiguration.DomainName,
        Implementation = DataSetCategoryConfiguration.ImplementationName,
        DisplayName = "Finance",
    };

    private static async IAsyncEnumerable<CategoryDomainConfiguration> Rows()
    {
        yield return new CategoryDomainConfiguration
        {
            Id = Id,
            Name = Name,
            DisplayName = "Finance",
            Implementation = DataSetCategoryConfiguration.ImplementationName,
            TenantId = Tenant,
        };

        await Task.CompletedTask.ConfigureAwait(false);
    }
}
