using System;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Users.Models;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// Judges what a preferences update states, and applies it to the stored preferences only when all of it is acceptable (FDW-3061).
/// </summary>
/// <remarks>
/// Why one place: the update endpoint stays an orchestrator, and the rules for a colour mode, a time zone and the legacy
/// <c>darkMode</c> flag are written once where a test can reach them. Nothing is stored when any part of the update is refused.
/// </remarks>
public static class UserPreferenceChanges
{
    /// <summary>Checks an update and, when it is acceptable, applies it to the preferences.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="request">What the person stated; a field that is null is left as it is.</param>
    /// <param name="preferences">The stored preferences to change.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <returns>Success, or the refusal that names the value and says what is accepted.</returns>
    [ReturnsResultCodeRange(21040, 21043)]
    public static Result Apply<TOwner>(
        UpdateUserPreferencesRequest request, IUserPreferencesImplementationConfiguration preferences, ILogger<TOwner> logger)
    {
        var colorMode = ColorModeStated(request, logger, out var chosen);
        if (!colorMode.IsSuccess) return colorMode;

        var zone = TimeZoneStated(request.Timezone, logger);
        if (!zone.IsSuccess) return zone;

        if (request.ThemeName is not null) preferences.ThemeName = request.ThemeName;
        if (chosen is not null)
        {
            preferences.ColorMode = chosen;
            preferences.DarkMode = string.Equals(chosen, UserColorModes.Dark, StringComparison.Ordinal);
        }

        if (request.Language is not null) preferences.Language = request.Language;
        if (request.Timezone is not null) preferences.Timezone = request.Timezone;
        return Result.Succeeded();
    }

    // The mode the update chooses: its colorMode, or the one its legacy darkMode flag means. Both stated must agree.
    [ReturnsResultCodeRange(21040, 21041)]
    private static Result ColorModeStated<TOwner>(UpdateUserPreferencesRequest request, ILogger<TOwner> logger, out string? chosen)
    {
        chosen = null;
        if (request.ColorMode is null)
        {
            chosen = request.DarkMode switch
            {
                true => UserColorModes.Dark,
                false => UserColorModes.Light,
                null => null,
            };
            return Result.Succeeded();
        }

        if (!UserColorModes.All.Contains(request.ColorMode, StringComparer.Ordinal))
        {
            return Failure.From(UserEndpointLog<TOwner>.ColorModeNotOffered(logger, request.ColorMode));
        }

        var isDark = string.Equals(request.ColorMode, UserColorModes.Dark, StringComparison.Ordinal);
        if (request.DarkMode is { } darkMode && darkMode != isDark)
        {
            return Failure.From(UserEndpointLog<TOwner>.ColorModeAndDarkModeDisagree(logger, request.ColorMode, darkMode));
        }

        chosen = request.ColorMode;
        return Result.Succeeded();
    }

    // A time zone is good exactly when the server can resolve it, which is what everything that later reads it does. Asked without a throw
    // (FDW-5189): a zone the server does not have, or whose data it cannot read, is not one it resolves.
    [ReturnsResultCodeRange(21042, 21043)]
    private static Result TimeZoneStated<TOwner>(string? timeZoneId, ILogger<TOwner> logger)
    {
        if (timeZoneId is null) return Result.Succeeded();
        if (string.IsNullOrWhiteSpace(timeZoneId)) return Failure.From(UserEndpointLog<TOwner>.TimeZoneEmpty(logger));

        return TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out _)
            ? Result.Succeeded()
            : Failure.From(UserEndpointLog<TOwner>.TimeZoneNotKnown(logger, timeZoneId));
    }
}
