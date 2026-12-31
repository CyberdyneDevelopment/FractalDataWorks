using Fdw.Results;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// What an evaluation type adds to the host (FDW-9499): called by <see cref="EvaluationTypes"/>' Register and Initialize for every option, so no option sets a phase of its own
/// (STC002).
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
internal interface IEvaluationTypeWiring
{
    /// <summary>Registers the type's factory, the provider of its table and its service provider, and decorates the domain's <see cref="IEvaluationServiceProvider"/> with the type.</summary>
    /// <param name="builder">The host builder, which already holds the domain's <see cref="IEvaluationServiceProvider"/>.</param>
    /// <param name="loggerFactory">The host's logger factory, which a type's own registration logs through.</param>
    /// <returns>The builder, or the failure that stops the host.</returns>
    Result<IHostApplicationBuilder> RegisterTypeServices(IHostApplicationBuilder builder, ILoggerFactory? loggerFactory);

    /// <summary>Attaches the provider of the type's table to <see cref="EvaluationConfigurationProvider"/> under the type's name.</summary>
    /// <param name="host">The started host.</param>
    /// <returns>The host, or the failure that stops it: a refused attach.</returns>
    Result<IHost> AttachConfigurationProvider(IHost host);
}
