using System;
using System.Diagnostics.CodeAnalysis;

namespace Fdw.Collections.Attributes;

/// <summary>
/// States, on an assembly, that it declares a type option of a collection under a name, and the Id the option declares where that Id
/// could be read (FDW-5893).
/// </summary>
/// <remarks>
/// <para>
/// Why: a type option's Id is a literal in its constructor chain, which a reader that has only an assembly's metadata cannot see. The
/// Collections generator writes one of these for every <c>[TypeOption]</c> class of an assembly's own source, so an analyzer finds a
/// named result code's number by collection and name without reading code it does not own.
/// </para>
/// <para>
/// Nobody writes this attribute: <c>DeclaredTypeOptionIdsGenerator</c> emits it as <c>DeclaredTypeOptionIds.g.cs</c>. A missing
/// <see cref="Id"/> means the option exists and its number could not be read at compile time; it does not mean there is no such name.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
[ExcludeFromCodeCoverage]
public sealed class DeclaredTypeOptionIdAttribute : Attribute
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DeclaredTypeOptionIdAttribute"/> class.
    /// </summary>
    /// <param name="collection">The collection the option belongs to.</param>
    /// <param name="name">The option's name in that collection.</param>
    public DeclaredTypeOptionIdAttribute(Type collection, string name)
    {
        Collection = collection;
        Name = name;
    }

    /// <summary>
    /// Gets the collection the option belongs to.
    /// </summary>
    public Type Collection { get; }

    /// <summary>
    /// Gets the option's name in its collection.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets or sets the Id the option declares, as invariant text; <see langword="null"/> where the generator could not read it.
    /// </summary>
    public string? Id { get; set; }
}
