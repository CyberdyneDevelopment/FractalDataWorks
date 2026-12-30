using System;

namespace Fdw.Services.Data.Abstractions;

/// <summary>One field of a configuration that may state a <c>${name}</c> placeholder (FDW-8433).</summary>
public sealed class SlotPlaceholderField
{
    /// <summary>Initializes a new instance of the <see cref="SlotPlaceholderField"/> class.</summary>
    /// <param name="name">The field's property name, which a refusal states.</param>
    /// <param name="read">Reads the field's text.</param>
    /// <param name="write">Writes the field's filled text.</param>
    public SlotPlaceholderField(string name, Func<string?> read, Action<string> write)
    {
        Name = name;
        Read = read;
        Write = write;
    }

    /// <summary>Gets the field's property name.</summary>
    public string Name { get; }

    /// <summary>Gets the function that reads the field's text.</summary>
    public Func<string?> Read { get; }

    /// <summary>Gets the action that writes the field's filled text.</summary>
    public Action<string> Write { get; }
}
