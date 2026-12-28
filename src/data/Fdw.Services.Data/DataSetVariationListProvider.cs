using System.Collections.Generic;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>Reads the list of data set variations from the <c>data.DataSetVariationList</c> view (FDW-3638).</summary>
/// <remarks>
/// The view joins a variation's data set row to its own row, so a lookup by owner, by the data set it varies, by its parent or by its name is
/// one domain-record query. The view is read only: its members are saved, read whole and retired through the data set provider, which the
/// variation provider calls. A variation's <c>Description</c> is the one of its data set, kept in the descriptions table, so the view does not carry it: the
/// query that reads a page joins each variation's own text to its row (FDW-8144). A search looks in a variation's name, its display name and that description;
/// a variation holds no fields, joins or aggregates, and a sample attached to it is not searched, since the list does not show it and its reader needs a
/// permission the list does not ask.
/// </remarks>
public sealed class DataSetVariationListProvider
    : DomainConfigurationProviderBase<IDataSetVariationImplementationConfiguration, DataSetVariationDomainConfiguration>,
      IConfigurationOwnText<DataSetVariationDomainConfiguration>,
      IConfigurationTableCarriesTenant
{
    private const string DataSetType = "DataSet";

    private readonly IDescriptionQueries _queries;

    /// <summary>Initializes a new instance of the <see cref="DataSetVariationListProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from.</param>
    /// <param name="pathName">The schema the view lives in -- passed by its registration.</param>
    /// <param name="containerName">The view -- passed by its registration.</param>
    /// <param name="queries">Lets the list search the variations' descriptions and read each one's own with its row (FDW-8144).</param>
    public DataSetVariationListProvider(
        ILogger<DataSetVariationListProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName,
        IDescriptionQueries queries)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        _queries = queries;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } =
        [nameof(DataSetVariationDomainConfiguration.Name), nameof(DataSetVariationDomainConfiguration.DisplayName)];

    /// <inheritdoc />
    public string DescriptionType => DataSetType;

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc />
    public void SetOwnText(DataSetVariationDomainConfiguration record, string text) => record.Description = text;
}
