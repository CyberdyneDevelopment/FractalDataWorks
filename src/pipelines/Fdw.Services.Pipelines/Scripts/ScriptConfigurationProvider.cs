using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Scripts;

/// <summary>Supplies the stored scripts: the domain rows, each naming its implementation.</summary>
/// <remarks>
/// A stored script's <c>Description</c> is not a column of its implementation table (FDW-7323, a group of FDW-6208): it is a row of the descriptions table under the
/// description type <c>SqlScript</c>, written in the unit of the save, joined to its row in a list read and read for a member read by itself, and removed with the
/// member. The text is kept under the Id of the domain row, which the provider stamps onto the implementation. A list search finds a script by its name and its
/// description (FDW-8145).
/// </remarks>
public sealed class ScriptConfigurationProvider
    : DomainConfigurationProviderBase<ISqlScriptImplementationConfiguration>,
      IScriptConfigurationProvider,
      IConfigurationWriteObserver<ISqlScriptImplementationConfiguration>,
      IConfigurationOwnText<ISqlScriptImplementationConfiguration>,
      IReferencedConfigurationProvider<ISqlScriptImplementationConfiguration>,
      IConfigurationTableCarriesTenant
{
    private const string OwnType = SqlScriptDescriptionType.OptionName;
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionQueries _queries;

    /// <summary>Initializes a new instance of the <see cref="ScriptConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in.</param>
    /// <param name="containerName">The container its rows live in.</param>
    /// <param name="writer">Writes each description in the unit of its save (FDW-7323).</param>
    /// <param name="queries">Reads each member's description, and makes the query parts a list search over them is made of (FDW-8145).</param>
    public ScriptConfigurationProvider(
        ILogger<ScriptConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName,
        IDescriptionWriter writer,
        IDescriptionQueries queries)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        _writer = writer;
        _queries = queries;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(DomainConfiguration.Name)];

    /// <inheritdoc />
    public string DescriptionType => OwnType;

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc />
    public void SetOwnText(ISqlScriptImplementationConfiguration record, string text) => record.Description = text;

    /// <inheritdoc />
    /// <remarks>A member saved with no text removes the one it had; nothing invents one.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Written(ISqlScriptImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.Describe(OwnType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken);

    /// <inheritdoc />
    /// <remarks>A member's descriptions name it, so they go with it, in every language, before it is retired.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.DeleteAbout(OwnType, memberId, unit, cancellationToken);
}
