using Fdw.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// The type an update saves a graph as (FDW-6718): the stored one. A request that leaves the type out keeps it; one that states another is refused, because changing a
/// pipeline's type is not part of an update.
/// </summary>
public static class GraphUpdateType
{
    /// <summary>Chooses the type an update saves.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="requested">What the request states, or null when it leaves the type out.</param>
    /// <param name="stored">The stored pipeline's implementation.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The type to save as, or the coded refusal.</returns>
    [ReturnsResultCodes(20848)]
    public static Result<string> Choose<TOwner>(string? requested, string stored, ILogger<TOwner>? logger = null)
    {
        // An absent type keeps the stored one: the same field of the stored record, which an update that omits a field keeps.
        if (string.IsNullOrWhiteSpace(requested))
            return Result<string>.Succeeded(stored);

        return string.Equals(requested, stored, StringComparison.Ordinal)
            ? Result<string>.Succeeded(stored)
            : Failure.From(GraphImplementationLog<TOwner>.ImplementationChanged(logger ?? NullLogger<TOwner>.Instance, requested, stored));
    }
}
