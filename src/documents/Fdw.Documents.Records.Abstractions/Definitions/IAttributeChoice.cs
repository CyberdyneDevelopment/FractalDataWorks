namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>One choice an attribute offers (FDW-9034).</summary>
public interface IAttributeChoice
{
    /// <summary>Gets the code stored when the choice is made.</summary>
    string Code { get; }

    /// <summary>Gets the label shown for the choice.</summary>
    string Label { get; }
}
