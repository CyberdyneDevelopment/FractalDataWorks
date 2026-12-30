using Fdw.Results;

namespace Fdw.Services.EtlMappers.Abstractions;

/// <summary>
/// Provider interface for ETL row mappers.
/// Acts as a factory registry for creating mapper instances.
/// </summary>
/// <remarks>
/// Unlike IDomainServiceProvider, this provider creates mappers on-demand from configuration
/// rather than looking them up by name/id. Mappers are lightweight utilities, not full services.
/// </remarks>
public interface IEtlRowMapperProvider
{
    /// <summary>
    /// Creates a mapper using the specified configuration.
    /// </summary>
    /// <param name="configuration">The mapper configuration.</param>
    /// <returns>A result containing the created mapper or failure information.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    Result<IEtlRowMapper> Create(EtlRowMapperConfiguration configuration);

    /// <summary>
    /// Registers a mapper factory for a service option type.
    /// </summary>
    /// <param name="implementation">The service type name (e.g., "Pooled", "Dynamic").</param>
    /// <param name="factory">The factory to register.</param>
    void Register(string implementation, IEtlRowMapperFactory factory);

    /// <summary>
    /// Gets the default mapper type name.
    /// </summary>
    string DefaultMapperType { get; }
}
