using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Scripts;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>Saves a stored script through the domain provider and reads it back as the API answers it.</summary>
public static class ScriptSave
{
    /// <summary>Saves the script.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="provider">The stored scripts.</param>
    /// <param name="script">The stored script, already checked.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The script as it was saved, or the failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<ScriptPayload>> Save<TOwner>(ScriptConfigurationProvider provider, SqlScriptConfiguration script, ILogger<TOwner> logger, CancellationToken ct)
        => Write(provider, script, logger, mayCreate: true, ct);

    /// <summary>Updates the script it identifies; a script removed since it was read is not brought back.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="provider">The stored scripts.</param>
    /// <param name="script">The stored script, already checked, carrying the Id of the script it replaces.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The script as it was saved, or the failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<ScriptPayload>> Update<TOwner>(ScriptConfigurationProvider provider, SqlScriptConfiguration script, ILogger<TOwner> logger, CancellationToken ct)
        => Write(provider, script, logger, mayCreate: false, ct);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<ScriptPayload>> Write<TOwner>(
        ScriptConfigurationProvider provider, SqlScriptConfiguration script, ILogger<TOwner> logger, bool mayCreate, CancellationToken ct)
    {
        var saved = mayCreate
            ? await provider
                .Save(script, ScriptPayloadReader.DomainName, ScriptPayloadReader.ImplementationName, script.Name, ct)
                .ConfigureAwait(false)
            : await provider
                .Update(script, ScriptPayloadReader.DomainName, ScriptPayloadReader.ImplementationName, script.Name, ct)
                .ConfigureAwait(false);
        if (!saved.IsSuccess)
        {
            return saved.PassUp<ScriptPayload>();
        }

        return await ScriptRead.Read(provider, script.Name, logger, ct).ConfigureAwait(false);
    }
}
