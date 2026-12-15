using System.Diagnostics.CodeAnalysis;
using Fdw.Abstractions;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.ServiceTypes.Logging;
using Fdw.ServiceTypes.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Abstractions;

/// <summary>
/// The factory of a service type that has no service to build.
/// </summary>
/// <remarks>
/// Every method fails, and that is the point. A service type closing IServiceType with
/// <see cref="NullService"/> has declared it builds nothing, so a call here means something asked
/// it to build anyway — a wiring mistake, not a condition to absorb. Handing back
/// <see cref="NullService.Instance"/> would let that mistake run and surface somewhere unrelated to
/// its cause.
/// </remarks>
[ExcludeFromCodeCoverage]
public sealed class NullServiceFactory : IServiceFactory<NullService, IServiceConfiguration>
{
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="NullServiceFactory"/> class.</summary>
    /// <param name="logger">The logger the refusals of this factory are written to.</param>
    public NullServiceFactory(ILogger<NullServiceFactory>? logger = null)
    {
        _logger = logger ?? NullLogger<NullServiceFactory>.Instance;
    }

    /// <inheritdoc />
    public IGenericResult<NullService> Create(IServiceConfiguration configuration) => Failure<NullService>();

    /// <inheritdoc />
    IGenericResult<NullService> IServiceFactory<NullService>.Create(IGenericConfiguration configuration)
        => Failure<NullService>();

    /// <inheritdoc />
    public IGenericResult<T> Create<T>(IGenericConfiguration configuration)
        where T : IGenericService
        => Failure<T>();

    /// <inheritdoc />
    IGenericResult<IGenericService> IServiceFactory.Create(IGenericConfiguration configuration)
        => Failure<IGenericService>();

    private IGenericResult<T> Failure<T>()
    {
        return GenericResult<T>.Failure(
            ServiceTypeResultCodes.ByName("NoServiceToExecute"),
            _logger,
            ResultDetails.Create("CommandType", "Create")
                .With("ServiceTypeName", nameof(NullServiceFactory)));
    }
}
