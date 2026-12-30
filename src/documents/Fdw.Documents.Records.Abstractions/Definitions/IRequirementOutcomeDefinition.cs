namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>
/// An outcome a history event can record, such as Approved, Denied, Commented or Held (FDW-9111). The values an organization offers for <see cref="IRequirementEvent.Outcome"/> are its definitions of this kind, so a
/// console reads them from the definition routes. FDW checks the member is given, never that its code is one of these: an application may keep its own set.
/// </summary>
public interface IRequirementOutcomeDefinition : IScopedDefinition
{
    /// <summary>Gets the name shown for the value.</summary>
    string Name { get; }
}
