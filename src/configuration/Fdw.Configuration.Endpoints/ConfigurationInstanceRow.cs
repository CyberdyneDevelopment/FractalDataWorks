using System;
using System.Collections.Generic;
using Fdw.Configuration.Endpoints.Logging;
using Fdw.Conventions;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Configuration.Endpoints;

/// <summary>The columns every configuration instance can have, read from a stored row.</summary>
/// <param name="Id">The unique identifier.</param>
/// <param name="Name">The name.</param>
/// <param name="ServiceType">The service type, or null when none is stored.</param>
/// <param name="CreatedAt">The creation time, or null when none is stored.</param>
/// <param name="ModifiedAt">The time of the last modification, or null when none is stored.</param>
internal sealed record ConfigurationInstanceRow(Guid Id, string Name, string? ServiceType, DateTime? CreatedAt, DateTime? ModifiedAt)
{
    /// <summary>Reads the columns of a stored row.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="row">The stored row.</param>
    /// <param name="container">The container of the row.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The columns, or a failure when the row has no Id or Name, or holds something else than a date and time in a time column.</returns>
    [ReturnsResultCodes(91004)]
    internal static Result<ConfigurationInstanceRow> Read<TOwner>(
        IReadOnlyDictionary<string, object?> row, IDataContainer container, ILogger<TOwner> logger)
    {
        if (!row.TryGetValue("Name", out var nameValue) || nameValue?.ToString() is not { } name)
            return Failure.From(ConfigurationEndpointLog<TOwner>.InstanceRowIncomplete(logger, LogPlaceholders.Null, container.Name, "Name"));

        if (!row.TryGetValue("Id", out var idValue) || idValue is not Guid id)
            return Failure.From(ConfigurationEndpointLog<TOwner>.InstanceRowIncomplete(logger, name, container.Name, "Id"));

        if (!ReadTime(row, "CreatedAt", out var createdAt))
            return Failure.From(ConfigurationEndpointLog<TOwner>.InstanceRowIncomplete(logger, name, container.Name, "CreatedAt"));

        if (!ReadTime(row, "ModifiedAt", out var modifiedAt))
            return Failure.From(ConfigurationEndpointLog<TOwner>.InstanceRowIncomplete(logger, name, container.Name, "ModifiedAt"));

        return Result<ConfigurationInstanceRow>.Succeeded(new ConfigurationInstanceRow(
            id, name, row.TryGetValue("Type", out var type) ? type?.ToString() : null, createdAt, modifiedAt));
    }

    // A time stored with an offset is answered in UTC; one stored without an offset is answered as it is stored.
    private static bool ReadTime(IReadOnlyDictionary<string, object?> row, string column, out DateTime? time)
    {
        row.TryGetValue(column, out var stored);
        time = stored switch
        {
            DateTimeOffset withOffset => withOffset.UtcDateTime,
            DateTime withoutOffset => withoutOffset,
            _ => null,
        };
        return time is not null || stored is null;
    }
}
