namespace Fdw.Services.Data.Abstractions;

/// <summary>
/// How a container that the caller's recorded read did not find stands (FDW-7988): refused, with the reason, or not recorded anywhere it could be hidden, so a
/// run may look it up.
/// </summary>
/// <param name="Refusal">Why it may not be used, in words that say what is not visible; null when it may be looked up.</param>
/// <param name="PathValue">The value of the path the container is in, as the store states it (the schema of a SQL store); empty for a refusal.</param>
public sealed record UnrecordedContainerStanding(string? Refusal, string PathValue)
{
    /// <summary>Gets whether a run may look the container up.</summary>
    public bool MayLookUp => Refusal is null;

    /// <summary>A container a run may not use.</summary>
    /// <param name="refusal">Why.</param>
    /// <returns>The standing.</returns>
    public static UnrecordedContainerStanding Refused(string refusal) => new(refusal, string.Empty);

    /// <summary>A container that is not recorded, which a run may look up.</summary>
    /// <param name="pathValue">The value of the path it is in.</param>
    /// <returns>The standing.</returns>
    public static UnrecordedContainerStanding NotRecorded(string pathValue) => new(null, pathValue);
}
