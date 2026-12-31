using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Fdw.LogOwners;

/// <summary>
/// Slots that must have the same type, such as the parameter of an interface's method and of each method that implements it, with what flows into them.
/// </summary>
internal sealed class SlotGroup(string key)
{
    /// <summary>Gets what the group is compared by.</summary>
    public string Key { get; } = key;

    /// <summary>Gets the slots.</summary>
    public List<Slot> Slots { get; } = [];

    /// <summary>Gets the owners of the typed loggers that flow in.</summary>
    public HashSet<Owner> Owners { get; } = [];

    /// <summary>Gets the keys of the slots that flow in.</summary>
    public HashSet<string> From { get; } = [];

    /// <summary>Gets the places that keep the method from taking a type parameter: one that uses the method as a value.</summary>
    public List<string> NotGeneric { get; } = [];

    /// <summary>Gets the places whose logger has no owner that can be read, such as one made with a category in text.</summary>
    public List<string> Unread { get; } = [];

    /// <summary>Gets or sets whether a Log class is given a logger of the group, or of one it flows into. Any other logger stays plain.</summary>
    public bool Needed { get; set; }

    /// <summary>
    /// Gets or sets what keeps the slots plain: a declaration outside the solution, or a contract that several classes implement;
    /// <see langword="null"/> when nothing does.
    /// </summary>
    public string? Outside { get; set; }

    /// <summary>Gets the owner that is written; <see langword="null"/> when the group stays plain.</summary>
    public Owner? Written => Needed ? Owner : null;

    /// <summary>Gets or sets the owner decided; <see langword="null"/> until it is.</summary>
    public Owner? Owner { get; set; }

    /// <summary>Gets or sets why no owner could be decided.</summary>
    public string? Reason { get; set; }

    /// <summary>Whether every slot is the parameter of a method that can take a type parameter.</summary>
    public bool CanBeGeneric => NotGeneric.Count == 0 && Slots.All(slot => slot.Method is { MethodKind: MethodKind.Ordinary });
}
