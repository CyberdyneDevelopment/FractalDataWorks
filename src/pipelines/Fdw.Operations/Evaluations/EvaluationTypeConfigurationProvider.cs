using Fdw.Operations.Configuration;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// The table of one evaluation type (FDW-9499), as the type's option registers it under its name with the evaluation domain. Its rules hang from the domain row
/// (<c>workflow.EvaluationRule</c> declares its owner key to <c>workflow.Evaluation</c>), so a new type never edits the rule table.
/// </summary>
/// <typeparam name="TConfiguration">The type's configuration.</typeparam>
public sealed class EvaluationTypeConfigurationProvider<TConfiguration>
    : ImplementationProviderBase<TConfiguration, IEvaluationImplementationConfiguration>
    where TConfiguration : class, IEvaluationImplementationConfiguration, new()
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationTypeConfigurationProvider{TConfiguration}"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection the table is on.</param>
    /// <param name="pathName">The table's path.</param>
    /// <param name="containerName">The table.</param>
    public EvaluationTypeConfigurationProvider(
        ILogger<EvaluationTypeConfigurationProvider<TConfiguration>> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
    }
}
