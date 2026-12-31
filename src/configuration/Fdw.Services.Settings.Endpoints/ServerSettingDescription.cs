using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Settings.Endpoints.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Settings.Endpoints;

/// <summary>Reads a server setting's description for the answer, the one way the get and update routes read it (FDW-10803).</summary>
internal static class ServerSettingDescription
{
    /// <summary>
    /// Reads the setting's description into <paramref name="detail"/>. A read that fails leaves the description empty, logs the cause, and answers the notice that
    /// says so; no text stands in. The language a description read needs is itself a server setting, so a server that states none fails this read, and the route
    /// that shows the setting answers it the same as the route that updates it: with the setting and the notice, not a failure.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="reader">Reads the description.</param>
    /// <param name="logger">Logs the cause of a read that fails.</param>
    /// <param name="detail">The setting shown; its description is set when the read succeeds.</param>
    /// <param name="settingName">The setting's name, for the log and the notice.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The notice for a description that could not be read, or no value when it was read; the cancel of a read that was cancelled.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<string?>> FillOrNotice<TOwner>(
        IDescriptionReader reader, ILogger<TOwner> logger, ServerSettingDetailDto detail, string settingName, CancellationToken cancellationToken)
    {
        var filled = await reader.Fill<ServerSettingDetailDto>(
            ServerSettingDescriptionType.OptionName, DescriptionTextSubType.OptionName, [detail], item => item.Id, (item, text) => item.Description = text, cancellationToken)
            .ConfigureAwait(false);
        // A cancelled request passes up as cancelled, not as a read that could not be done: nothing stands in for a cancellation (FDW-10803).
        if (filled.IsCancelled)
            return filled.PassUp<string?>();

        if (filled.IsFailure)
        {
            // The answer is decided: the setting is shown without its description, and the notice says so.
            var notice = string.Empty;
            filled.LogAndEnd(reason =>
            {
                var notRead = SettingsEndpointLog<TOwner>.DescriptionNotRead(logger, settingName, reason.Message);
                notice = ((IClientMessage)notRead).ClientText;
                return notRead;
            });
            return Result<string?>.Succeeded(notice);
        }

        return Result<string?>.NoValue();
    }
}
