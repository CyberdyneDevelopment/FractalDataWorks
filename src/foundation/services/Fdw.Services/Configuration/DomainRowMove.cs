using Fdw.Commands.Data.Abstractions;

namespace Fdw.Services.Configuration;

/// <summary>
/// The columns a move of a domain row to another implementation writes. Narrower than the domain record on purpose: the move touches the
/// implementation and the name, which a save that moves and renames the member gives it (FDW-6806, FDW-9987), and nothing else on the row.
/// </summary>
[UpdateRecord]
internal sealed class DomainRowMove
{
    /// <summary>Gets or sets the implementation the member moves to.</summary>
    public string Implementation { get; set; } = string.Empty;

    /// <summary>Gets or sets the name the member is to have: its own, or the new one of a save that also renames it.</summary>
    public string Name { get; set; } = string.Empty;
}
