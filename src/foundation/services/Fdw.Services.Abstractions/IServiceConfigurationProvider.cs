using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;

namespace Fdw.Services.Abstractions;

/// <summary>
/// The type-erased surface of a configuration provider: the three operations a parent provider
/// performs on a typed-body provider it holds by discriminator.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IServiceConfigurationProvider
{
    /// <summary>Reads a configuration record by its durable id.</summary>
    /// <param name="id">The durable identifier of the record.</param>
    /// <param name="ct">A cancellation token.</param>
    /// <returns>The record, widened to the configuration abstraction.</returns>
    Task<Result<IGenericConfiguration>> Get(Guid id, CancellationToken ct = default);

    /// <summary>Gets a configuration by name.</summary>
    /// <param name="name">The configuration's name.</param>
    /// <param name="ct">Cancels the lookup.</param>
    /// <returns>The configuration, or a structured failure.</returns>
    Task<Result<IGenericConfiguration>> Get(string name, CancellationToken ct = default);

    /// <summary>Saves a configuration record.</summary>
    /// <param name="record">The record to save.</param>
    /// <param name="ct">A cancellation token.</param>
    /// <returns>Success, or a failure naming why the record could not be saved.</returns>
    Task<Result> Save(IGenericConfiguration record, CancellationToken ct = default);

    /// <summary>Deletes a configuration record by its durable id.</summary>
    /// <param name="id">The durable identifier of the record.</param>
    /// <param name="ct">A cancellation token.</param>
    /// <returns>Success, or a failure naming why the record could not be deleted.</returns>
    Task<Result> Delete(Guid id, CancellationToken ct = default);
}
