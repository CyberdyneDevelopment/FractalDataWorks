using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Calculations.Abstractions;

/// <summary>
/// In-memory registry of loaded calculation entities.
/// Supports lookup by name or id and supports dynamic registration at startup.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ICalculationEntityProvider
{
    /// <summary>Gets a calculation entity by name.</summary>
    Task<Result<ICalculationEntity>> Get(string name, CancellationToken cancellationToken = default);

    /// <summary>Gets a calculation entity by its unique identifier.</summary>
    Task<Result<ICalculationEntity>> Get(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Returns all registered calculation entities.</summary>
    Task<Result<IReadOnlyList<ICalculationEntity>>> Get(CancellationToken cancellationToken = default);
}
