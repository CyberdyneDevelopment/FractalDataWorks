using System;
using System.Text.Json;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Clients.Models;
using Fdw.Operations.Policies;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>
/// Maps a policy between its stored configuration and the payload of the <c>/policies</c> routes (FDW-9493). The payload's configuration is read into the type's own
/// configuration class (<see cref="IPolicyType.NewConfiguration"/>), so a member the type does not declare is never stored and one it declares is read as the type reads it.
/// </summary>
public static class PolicyMapper
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>The payload of a stored policy.</summary>
    /// <param name="stored">The policy as the policy configuration provider reads it, whole.</param>
    /// <returns>The payload.</returns>
    public static PolicyPayload ToPayload(IPolicyImplementationConfiguration stored) => new()
    {
        Id = stored.Id,
        Name = stored.Name,
        Description = stored.Description,
        Type = stored.Implementation,
        Configuration = JsonSerializer.SerializeToElement(stored, stored.GetType(), Web),
    };

    /// <summary>The type a payload states, refused when no option of <c>PolicyTypes</c> has that name.</summary>
    /// <param name="payload">The payload.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The type, or the refusal.</returns>
    [ReturnsResultCodes(20024)]
    public static Result<IPolicyType> TypeOf(PolicyPayload payload, ILogger logger)
    {
        var type = PolicyTypes.ByName(payload.Type);
        return ReferenceEquals(type, PolicyTypes.NotFound)
            ? PolicyRefusal.Of<IPolicyType>(payload.Name, $"'{payload.Type}' is not a policy type (GET /policies/types)", logger)
            : Result<IPolicyType>.Succeeded(type);
    }

    /// <summary>The configuration a payload states, read into its type's configuration class.</summary>
    /// <param name="payload">The payload.</param>
    /// <param name="type">The payload's type.</param>
    /// <param name="id">The policy's Id: a new one on a create, the stored one on a replace.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The configuration, or the refusal of a configuration that is not an object of the type's members.</returns>
    [ReturnsResultCodes(20024)]
    public static Result<IPolicyImplementationConfiguration> ToConfiguration(PolicyPayload payload, IPolicyType type, Guid id, ILogger logger)
    {
        if (payload.Configuration.ValueKind != JsonValueKind.Object)
        {
            return PolicyRefusal.Of<IPolicyImplementationConfiguration>(payload.Name, "the configuration is not stated as a JSON object ({} for a type that takes none)", logger);
        }

        IPolicyImplementationConfiguration? read;
        try
        {
            read = payload.Configuration.Deserialize(type.NewConfiguration().GetType(), Web) as IPolicyImplementationConfiguration;
        }
        catch (JsonException ex)
        {
            return PolicyRefusal.Of<IPolicyImplementationConfiguration>(payload.Name, $"the configuration does not read as a {type.Name} policy's: {ex.Message}", logger);
        }

        if (read is null)
        {
            return PolicyRefusal.Of<IPolicyImplementationConfiguration>(payload.Name, $"the configuration does not read as a {type.Name} policy's", logger);
        }

        read.Id = id;
        read.Description = payload.Description;
        return Result<IPolicyImplementationConfiguration>.Succeeded(read);
    }
}
