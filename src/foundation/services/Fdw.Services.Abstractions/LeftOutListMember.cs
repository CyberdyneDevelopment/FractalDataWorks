namespace Fdw.Services.Abstractions;

/// <summary>
/// A member a list could not compose and therefore answered without (FDW-8360): which one, of what implementation, and why, by code.
/// </summary>
/// <remarks>
/// The one rule of every list: a member it cannot compose is stated, with its code, in the list's answer; it is never left out without a word. Whether the read goes
/// on for the other members is the domain's: a domain that declares its lists go on answers one of these for each member left out, and every other domain fails the read
/// with that member's refusal (SERVICES-61006 for an implementation nothing is attached under, SERVICES-91006 for a member with no implementation row).
/// </remarks>
public class LeftOutListMember
{
    /// <summary>Gets or sets the member's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the implementation the member's row states.</summary>
    public string Implementation { get; set; } = string.Empty;

    /// <summary>Gets or sets the code of the refusal.</summary>
    public string? Code { get; set; }

    /// <summary>Gets or sets why the member could not be composed.</summary>
    public string Message { get; set; } = string.Empty;
}
