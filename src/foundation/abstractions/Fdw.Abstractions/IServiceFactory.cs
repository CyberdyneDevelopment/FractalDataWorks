using Fdw.Configuration;
using Fdw.Results;

namespace Fdw.Abstractions;

/// <summary>
/// Generic factory interface for creating Service instances
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IServiceFactory
{
    /// <summary>
    /// Creates a service instance of the specified type.
    /// </summary>
    /// <typeparam name="T">The type of service to create.</typeparam>
    /// <param name="configuration">The configuration for the service.</param>
    /// <returns>A result containing the created service or an error message.</returns>
    public Result<T> Create<T>(IGenericConfiguration configuration) where T : IGenericService;

    /// <summary>
    /// Creates a service instance.
    /// </summary>
    /// <param name="configuration">The configuration for the service.</param>
    /// <returns>A result containing the created service or an error message.</returns>
    Result<IGenericService> Create(IGenericConfiguration configuration);
}

/// <summary>
/// Generic factory interface for creating Service instances of a specific type.
/// </summary>
/// <typeparam name="TService">The type of service this factory creates</typeparam>
/// <remarks>
/// Why TService is invariant in 2.0 (FDW-8212): <see cref="Create(IGenericConfiguration)"/> answers a <see cref="Result{T}"/>, a union, and a
/// union's type parameter is invariant, so a factory of a derived service is no longer a factory of its base.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IServiceFactory<TService> : IServiceFactory
{
    /// <summary>
    /// Creates a service instance of the specified type.
    /// </summary>
    /// <param name="configuration">The configuration for the service.</param>
    /// <returns>A result containing the created service or an error message.</returns>
    new Result<TService> Create(IGenericConfiguration configuration);
}

/// <summary>
/// Generic factory interface for creating Service instances with specific service and configuration types.
/// Contravariant in TConfiguration; TService is invariant, as on <see cref="IServiceFactory{TService}"/>.
/// </summary>
/// <typeparam name="TService">The type of service this factory creates</typeparam>
/// <typeparam name="TConfiguration">The configuration type required by the service</typeparam>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IServiceFactory<TService, in TConfiguration> : IServiceFactory<TService>
    where TConfiguration : IGenericConfiguration
{
    /// <summary>
    /// Creates a service instance using the strongly-typed configuration.
    /// </summary>
    /// <param name="configuration">The strongly-typed configuration for the service.</param>
    /// <returns>A result containing the created service or an error message.</returns>
    Result<TService> Create(TConfiguration configuration);
}
