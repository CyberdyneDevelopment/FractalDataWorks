namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>
/// A status a requirement can have, such as Open, Waiting, Held or Met (FDW-9111). The values an organization offers for <see cref="IRecordRequirement.Status"/> are its definitions of this kind, so a
/// console reads them from the definition routes. FDW checks the member is given, never that its code is one of these: an application may keep its own set.
/// </summary>
public interface IRequirementStatusDefinition : IScopedDefinition
{
    /// <summary>Gets the name shown for the value.</summary>
    string Name { get; }
}
