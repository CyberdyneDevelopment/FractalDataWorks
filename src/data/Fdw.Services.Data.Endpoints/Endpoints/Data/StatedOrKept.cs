using Fdw.Conventions;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// What a member of a restated item holds (FDW-8005): what the request sends, else what the item holds already, so a member nobody mentions is
/// never cleared or reset. An empty text clears a text that may be absent; a member with no empty value is cleared by the item's clear list.
/// </summary>
internal static class StatedOrKept
{
    /// <summary>A value member: sent, else kept.</summary>
    [ApprovedFallback("an update that omits a field keeps the stored value")]
    internal static T Value<T>(T? sent, T kept)
        where T : struct => sent ?? kept;

    /// <summary>A text member that is always present, where empty is its absence: sent, else kept.</summary>
    [ApprovedFallback("an update that omits a field keeps the stored value")]
    internal static string Required(string? sent, string kept) => sent ?? kept;

    /// <summary>A text member that may be absent: sent, an empty one clearing it, else kept.</summary>
    internal static string? Optional(string? sent, string? kept)
    {
        if (sent is null) return kept;
        return sent.Length == 0 ? null : sent;
    }

    /// <summary>A value member that may be absent: none when cleared, else sent, else kept.</summary>
    [ApprovedFallback("an update that omits a field keeps the stored value")]
    internal static T? Clearable<T>(bool cleared, T? sent, T? kept)
        where T : struct => cleared ? null : sent ?? kept;

    /// <summary>A text member whose empty text is a value of its own: none when cleared, else sent, else kept.</summary>
    [ApprovedFallback("an update that omits a field keeps the stored value")]
    internal static string? ClearableText(bool cleared, string? sent, string? kept) => cleared ? null : sent ?? kept;
}
