using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Operations.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations;

/// <summary>The evaluations of a tenant, by name or Id (FDW-3936).</summary>
/// <remarks>
/// Evaluation's <c>Description</c> is not a column of its implementation table (FDW-7205, a group of FDW-6208): it is a row of the descriptions table under the
/// description type <c>Evaluation</c>, written in the unit of the save, read with every member this provider composes with its filled members, and removed with the member. The
/// text is kept under the Id of the domain row, which the provider stamps onto the implementation. A list search finds an evaluation by its name and its description (FDW-8146).
/// </remarks>
public sealed class EvaluationConfigurationProvider
    : DomainConfigurationProviderBase<IEvaluationImplementationConfiguration>,
      IEvaluationConfigurationProvider,
      IConfigurationWriteObserver<IEvaluationImplementationConfiguration>,
      IConfigurationOwnText<IEvaluationImplementationConfiguration>,
      IReferencedConfigurationProvider<IEvaluationImplementationConfiguration>
{
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionQueries _queries;

    /// <summary>Initializes a new instance of the <see cref="EvaluationConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="writer">Writes each evaluation's description in the unit of its save (FDW-7205).</param>
    /// <param name="queries">Lets a list search the descriptions of the evaluations and read each one's own with its row (FDW-8146).</param>
    public EvaluationConfigurationProvider(
        ILogger<EvaluationConfigurationProvider> logger,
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
    public string DescriptionType => EvaluationDescriptionType.OptionName;

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc />
    public void SetOwnText(IEvaluationImplementationConfiguration record, string text) => record.Description = text;

    /// <inheritdoc />
    /// <remarks>An evaluation saved with no text removes the one it had; nothing invents one.</remarks>
    public Task<IGenericResult> Written(IEvaluationImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.Describe(DescriptionType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken);

    /// <inheritdoc />
    /// <remarks>An evaluation's descriptions name it, so they go with it, in every language, before it is retired.</remarks>
    public Task<IGenericResult> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.DeleteAbout(DescriptionType, memberId, unit, cancellationToken);
}
