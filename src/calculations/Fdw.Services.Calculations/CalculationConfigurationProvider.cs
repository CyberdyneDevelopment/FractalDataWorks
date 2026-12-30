using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Calculations.Abstractions;
using Fdw.Services.Calculations.Commands;
using Fdw.Services.Calculations.Configuration;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Calculations;

/// <summary>Supplies the CalculationEntity configuration.</summary>
/// <remarks>
/// A calculation's <c>Description</c> is not a column of <c>calc.CalculationEntity</c> (FDW-6208): it is a row of the descriptions table under the
/// description type <c>Calculation</c>, written in the unit of the calculation's save, filled once for every set of composed calculations, joined to its
/// row in every page of domain records this provider reads (FDW-8145), and removed with the calculation. A list search finds a calculation by its name and its description.
/// </remarks>
public sealed class CalculationConfigurationProvider
    : DomainConfigurationProviderBase<ICalculationEntityImplementationConfiguration, CalculationEntityDomainConfiguration>,
      ICalculationConfigurationProvider,
      IPlacedConfigurationProvider<ICalculationEntityImplementationConfiguration>,
      IConfigurationWriteObserver<ICalculationEntityImplementationConfiguration>,
      IConfigurationReadObserver<ICalculationEntityImplementationConfiguration>,
      IConfigurationOwnText<CalculationEntityDomainConfiguration>,
      IReferencedConfigurationProvider<ICalculationEntityImplementationConfiguration>,
      IConfigurationTableCarriesTenant
{
    private const string OwnType = CalculationDescriptionType.OptionName;
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionReader _reader;
    private readonly IDescriptionQueries _queries;

    /// <summary>Initializes a new instance of the <see cref="CalculationConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="placement">Places each member this provider makes, in the unit of work that makes it (FDW-3692).</param>
    /// <param name="writer">Writes each calculation's description in the unit of the calculation's save (FDW-6208).</param>
    /// <param name="reader">Reads the descriptions of the calculations a read has just composed, once for the set (FDW-6208).</param>
    /// <param name="queries">The query parts a list search over the calculations' descriptions and the list's joined read of them are made of (FDW-8145).</param>
    public CalculationConfigurationProvider(
        ILogger<CalculationConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName,
        IConfigurationPlacement placement,
        IDescriptionWriter writer,
        IDescriptionReader reader,
        IDescriptionQueries queries)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        Placement = placement;
        _writer = writer;
        _reader = reader;
        _queries = queries;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(CalculationEntityDomainConfiguration.Name)];

    /// <inheritdoc />
    public string DescriptionType => OwnType;

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc />
    public void SetOwnText(CalculationEntityDomainConfiguration record, string text) => record.Description = text;

    /// <inheritdoc />
    public IConfigurationPlacement Placement { get; }

    /// <inheritdoc />
    public string PlacementKind => "Calculation";

    /// <inheritdoc />
    public bool Needs(ICalculationEntityImplementationConfiguration record) => true;

    /// <inheritdoc />
    /// <remarks>A calculation that carries no text removes the description it had; nothing is invented.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Written(ICalculationEntityImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.Describe(OwnType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken);

    /// <inheritdoc />
    /// <remarks>A calculation with no description row keeps an empty description; no other language's text and no column stands in for it.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Read(IReadOnlyList<ICalculationEntityImplementationConfiguration> records, DateTimeOffset? asOf, CancellationToken cancellationToken = default)
        => _reader.Fill(OwnType, DescriptionSubType, records, calculation => calculation.Id, (calculation, text) => calculation.Description = text, cancellationToken);

    /// <inheritdoc />
    /// <remarks>A calculation's descriptions name it, so they go with it, in every language, before it is retired.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.DeleteAbout(OwnType, memberId, unit, cancellationToken);
}
