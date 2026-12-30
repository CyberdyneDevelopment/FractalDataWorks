using System;
using Fdw.Configuration;
using Fdw.Results;

namespace Fdw.Services.Configuration;

/// <summary>
/// Declares that a provider decides, before anything is written, whether the caller may write or remove a member (FDW-8232).
/// </summary>
/// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
/// <remarks>
/// <para>
/// The base asks the gate at the start of every write of a member (<c>Save</c>, <c>Update</c> and <c>Create</c>, with or without a unit the caller opened)
/// and of every removal (<c>Delete</c> by id, by name, or into a unit), before a preparer runs and before any row is written. A removal is asked once the
/// member has been read by its id, in the delete's own unit, so the gate judges the member's name and not an id. A
/// refusal is the result of the write: nothing is written and a unit the caller opened is left for the caller to roll back.
/// </para>
/// <para>
/// The first gate is the settings domain's: a server setting is a row for the whole server, written only by a caller acting in the global tenant. The
/// database refuses the same write (its block predicate); the gate answers first, with a coded message, where the database would answer with an error
/// that names no rule.
/// </para>
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IConfigurationWriteGate<in TImplementationConfiguration>
    where TImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Says whether the caller may write <paramref name="record"/>.</summary>
    /// <param name="record">The member about to be written.</param>
    /// <returns>Success to go on; otherwise the refusal that is the write's result.</returns>
    Result Admits(TImplementationConfiguration record);

    /// <summary>Says whether the caller may remove the member with the durable id <paramref name="id"/>, whose stored name is <paramref name="name"/>.</summary>
    /// <param name="id">The member's durable id.</param>
    /// <param name="name">The name of the stored member the id names, read by the base before this is asked; a rule keyed by name judges this and never the id.</param>
    /// <returns>Success to go on; otherwise the refusal that is the removal's result.</returns>
    Result AdmitsRemoval(Guid id, string name);
}
