using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace Fdw.Results;

/// <summary>
/// Declares that a method returns what the arguments handed to some of its parameters carry, so a caller is read through them (FDW-5881).
/// </summary>
/// <remarks>
/// <para>
/// Why a declaration that names parameters and not a marker on the first one: what such a method returns depends on what its caller
/// hands it. A parameter that is a result (the failure the caller received, passed on) adds the codes of the argument; a parameter that
/// is a delegate returning a result, or a task of one, adds the codes the argument returns (a lambda by its returns, a method group by
/// its declared list). The codes the method adds of its own stay in <see cref="ReturnsResultCodesAttribute"/>.
/// </para>
/// <para>
/// Three more kinds of parameter can be named (FDW-6170). A message parameter adds the codes of the message the caller hands (a logged
/// message by its number, a method that makes a message by its declared list). A result-code parameter adds the code the caller hands (a
/// named code of a collection). A string parameter that the method looks a named code up by adds the code of that name: the attribute
/// states the collection with <see cref="Collection"/>, and the caller hands a constant name. A string parameter is named only with a
/// <see cref="Collection"/>, in an attribute that names string parameters only.
/// </para>
/// <para>
/// A parameter is named with <c>nameof</c>, so a rename carries the declaration. A parameter of any other kind is never named (FDW068
/// refuses it), and a delegate that returns a plain value or a boolean adds nothing. Several
/// attributes on one member add up. An implementation or override may name a parameter only where the member it replaces names the
/// parameter at the same position (FDW065).
/// </para>
/// <para>
/// A caller that hands an argument the reader cannot follow (a delegate held in a variable, a field or a property, a parameter passed
/// on, a lambda whose return is not known) is not read from the member's list alone: its codes are not known, and it says why.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
[ExcludeFromCodeCoverage]
public sealed class ReturnsCodesOfArgumentAttribute : Attribute
{
    /// <summary>
    /// Declares the parameters whose arguments the method returns the codes of.
    /// </summary>
    /// <param name="parameters">The names of the parameters, each written with <c>nameof</c>.</param>
    public ReturnsCodesOfArgumentAttribute(params string[] parameters)
    {
        Parameters = parameters;
    }

    /// <summary>
    /// Gets the names of the parameters whose arguments the method returns the codes of.
    /// </summary>
    public IReadOnlyList<string> Parameters { get; }

    /// <summary>
    /// Gets or sets the collection of named result codes that the named string parameters are looked up in (FDW-6170): the type whose
    /// <c>ByName</c> the method calls with the parameter. Stated only for string parameters.
    /// </summary>
    public Type? Collection { get; set; }
}
