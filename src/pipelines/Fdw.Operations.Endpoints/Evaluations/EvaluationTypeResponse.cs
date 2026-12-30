using System.Collections.Generic;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>A type of evaluation (FDW-3948, FDW-9546): what it judges, where it is attached, what its configuration takes and the values a rule of it may name.</summary>
public sealed class EvaluationTypeResponse
{
    /// <summary>Gets or sets the type's name, which an evaluation states as its type.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the name the console shows for the type.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Gets or sets what an evaluation of the type watches.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Gets or sets the permission that reads evaluations of this type (FDW-9867).</summary>
    public string ReadPermission { get; set; } = string.Empty;

    /// <summary>Gets or sets the permission that creates, replaces, attaches, detaches and turns on or off an evaluation of this type (FDW-9867).</summary>
    public string WritePermission { get; set; } = string.Empty;

    /// <summary>Gets or sets the permission that deletes an evaluation of this type (FDW-9867).</summary>
    public string DeletePermission { get; set; } = string.Empty;

    /// <summary>Gets or sets the subjects an evaluation of the type judges: names of EvaluationSubjects options.</summary>
    public IReadOnlyList<string> Judges { get; set; } = [];

    /// <summary>Gets or sets the kinds an evaluation of the type can be attached at: names of EvaluationSubjectKinds options.</summary>
    public IReadOnlyList<string> AttachesAt { get; set; } = [];

    /// <summary>Gets or sets the members of the type's configuration, which a create states in its configuration object.</summary>
    public IReadOnlyList<EvaluationConfigurationFieldResponse> ConfigurationFields { get; set; } = [];

    /// <summary>Gets or sets the values the type measures; a rule criteria names only these.</summary>
    public IReadOnlyList<EvaluationFieldResponse> Fields { get; set; } = [];
}
