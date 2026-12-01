namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>What a server-wide write scenario changed, so its after-scenario hook puts exactly that back.</summary>
internal sealed class ServerWideWriteState
{
    internal Answer? Answered { get; set; }

    // The server setting the scenario changed from the global tenant, and what the server stated before (null when it stated none).
    internal string? SettingChanged { get; set; }

    internal string? SettingBefore { get; set; }

    // The default theme before the scenario, and the theme it made the default, if it made one.
    internal string? DefaultThemeBefore { get; set; }

    internal string? ThemeMadeDefault { get; set; }

    // The second theme the scenario made because the server held one only (null when the server already held another), so the hook takes away that one and no other.
    internal string? ThemeCreated { get; set; }
}
