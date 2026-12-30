using System;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Buffering.Logging;
using Fdw.ServiceTypes;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Buffering;

/// <summary>
/// Reads a buffered writer's tuning values from the option that owns it (FDW-9639): the queue's capacity and the drain limit, each a declared default
/// resolved at registration. A value that is not declared, or is less than 1, stops registration with its own coded line.
/// </summary>
public static class BufferedWriterDefaults
{
    /// <summary>Resolves the options of a writer from the defaults its option declares.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="option">The option that owns the writer and declares its defaults.</param>
    /// <param name="writer">The buffered interface, for the failure lines.</param>
    /// <param name="fullQueueRule">What a call into the full queue does: the registration states it.</param>
    /// <param name="capacityField">The key of the queue's capacity.</param>
    /// <param name="drainSecondsField">The key of the drain limit, in seconds.</param>
    /// <param name="logger">The logger of the registration.</param>
    /// <returns>The writer's options; a failure, logged Critical, when either value is not declared as a whole number of at least 1.</returns>
    [ReturnsResultCodeRange(69639, 69640)]
    public static Result<BufferedWriterOptions> Resolve<TOwner>(
        ITypeOption option, string writer, IFullQueueRule fullQueueRule, string capacityField, string drainSecondsField, ILogger<TOwner> logger)
    {
        if (!TryDeclared(option, capacityField, out var capacity))
            return Failure.From(BufferedWriterLog<TOwner>.CapacityNotDeclared(logger, writer, option.Name, capacityField));

        if (!TryDeclared(option, drainSecondsField, out var drainSeconds))
            return Failure.From(BufferedWriterLog<TOwner>.DrainSecondsNotDeclared(logger, writer, option.Name, drainSecondsField));

        return Result<BufferedWriterOptions>.Succeeded(new BufferedWriterOptions(fullQueueRule, capacity, TimeSpan.FromSeconds(drainSeconds)));
    }

    private static bool TryDeclared(ITypeOption option, string field, out int value)
    {
        if (ServiceTypeDefaults.TryResolve(option, field, out var declared) && declared is int number && number >= 1)
        {
            value = number;
            return true;
        }

        value = 0;
        return false;
    }
}
