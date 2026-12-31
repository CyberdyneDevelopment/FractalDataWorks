using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Endpoints.Logging;
using Fdw.Services.Pipelines.Scripts;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>Reads a stored script by its name.</summary>
public static class ScriptRead
{
    /// <summary>Finds the script.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="provider">The stored scripts.</param>
    /// <param name="name">The script's name.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The script, or null when nothing has that name.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<ScriptPayload?>> Find<TOwner>(ScriptConfigurationProvider provider, string name, ILogger<TOwner> logger, CancellationToken ct)
    {
        var read = await provider.Get(name, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
        {
            return read.PassUp<ScriptPayload?>();
        }

        if (readValue is null)
        {
            return Result<ScriptPayload?>.NoValue();
        }

        if (readValue is not SqlScriptConfiguration script)
        {
            return Failure.From(ScriptEndpointLog<TOwner>.NotASqlScript(logger, name, readValue.Implementation));
        }

        return Result<ScriptPayload?>.Succeeded(ScriptPayloadWriter.Write(script));
    }

    /// <summary>Reads a script that was just saved.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="provider">The stored scripts.</param>
    /// <param name="name">The script's name.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The script, or the failure that says it cannot be read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<ScriptPayload>> Read<TOwner>(ScriptConfigurationProvider provider, string name, ILogger<TOwner> logger, CancellationToken ct)
    {
        var found = await Find(provider, name, logger, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
        {
            return found.PassUp<ScriptPayload>();
        }

        return foundValue is { } payload
            ? Result<ScriptPayload>.Succeeded(payload)
            : Failure.From(ScriptEndpointLog<TOwner>.SavedButUnreadable(logger, name));
    }
}
