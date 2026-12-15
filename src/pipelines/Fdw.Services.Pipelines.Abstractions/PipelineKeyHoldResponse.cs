using System;

namespace Fdw.Services.Pipelines.Clients.Abstractions;

/// <summary>
/// A hold that stands on a key (FDW-8012): the key, who placed the hold, when and why. A hold stops the waiting runs on the key from starting until it is released.
/// </summary>
public class PipelineKeyHoldResponse
{
    /// <summary>Gets or sets the key, as a pipeline states it: the text the hold is placed and released by.</summary>
    public required string Key { get; set; }

    /// <summary>Gets or sets the durable id of the person who placed the hold.</summary>
    public Guid HeldBy { get; set; }

    /// <summary>Gets or sets the account name of the person who placed the hold (FDW-8022): <see langword="null"/> unless <see cref="HeldByNameState"/> is <c>Shown</c>.</summary>
    public string? HeldByName { get; set; }

    /// <summary>Gets or sets what the answer says about that name (FDW-8022), the name of a <c>PersonNameStates</c> option.</summary>
    public required string HeldByNameState { get; set; }

    /// <summary>Gets or sets when the hold was placed, on the database's clock.</summary>
    public DateTimeOffset HeldAt { get; set; }

    /// <summary>Gets or sets why the key is held, as the person stated it.</summary>
    public required string Reason { get; set; }
}
