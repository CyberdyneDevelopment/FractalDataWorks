using System.Collections.Generic;

namespace Fdw.Operations.Endpoints.TypeCollections;

/// <summary>
/// Summary of a TypeOption within a TypeCollection.
/// </summary>
public sealed class TypeCollectionValueSummaryDto
{
    /// <summary>Gets or sets the option's id; for a collection whose ids are declared integers this is its declaration order.</summary>
    public object? Id { get; set; }

    /// <summary>Gets or sets the TypeOption name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the label to show a person, or null when the option carries none.</summary>
    public string? DisplayName { get; set; }

    /// <summary>Gets or sets the help text for the option, or null when the option carries none.</summary>
    public string? Description { get; set; }

    /// <summary>Gets or sets the option's category, or null when the option carries none.</summary>
    public string? Category { get; set; }

    /// <summary>Gets or sets the optional expected configuration properties for this TypeOption.</summary>
    public IReadOnlyList<string> ExpectedProperties { get; set; } = [];

    /// <summary>Gets or sets the required configuration properties for this TypeOption.</summary>
    public IReadOnlyList<string> RequiredProperties { get; set; } = [];

    /// <summary>
    /// Gets or sets the properties of this TypeOption that a container which states the option takes from its connection even when the connection states a different
    /// option (FDW-5562); empty for an option that has none. The option declares them, so the console holds no list of them.
    /// </summary>
    public IReadOnlyList<string> InheritableProperties { get; set; } = [];

    /// <summary>Gets or sets the levels the option may be stated at (FDW-3161); null for an option that does not say. A mode of evaluations on waiting runs states the levels it applies to, so the console offers the server only the modes that list the server.</summary>
    public IReadOnlyList<string>? Levels { get; set; }

    /// <summary>Gets or sets the parameters the option takes, for the console to build its picker from; empty when it declares none.</summary>
    public IReadOnlyList<TypeCollectionValueParameterDto> Parameters { get; set; } = [];

    /// <summary>
    /// Gets or sets whether this option can write the records a pipeline's stages rejected (FDW-1148); null for an option that
    /// does not say. A load step kind states it, and a reject step may use only a kind that does.
    /// </summary>
    public bool? AcceptsRejectedRecords { get; set; }

    /// <summary>
    /// Gets or sets the names of the columns the engine fills in for this option (FDW-1148); null for an option that does not
    /// say, an empty list for one that reserves none. The Reject load phase states the two a reject step's destination needs.
    /// </summary>
    public IReadOnlyList<string>? ReservedColumns { get; set; }

    /// <summary>
    /// Gets or sets the input nodes of a component kind (FDW-1395); null for an option that is not a component kind, an empty
    /// list for a kind with no inputs, which is a source.
    /// </summary>
    public IReadOnlyList<TypeCollectionValueNodeDto>? Inputs { get; set; }

    /// <summary>
    /// Gets or sets the output nodes of a component kind, error outputs included (FDW-1395); null for an option that is not a
    /// component kind, an empty list for a kind with no outputs, which is a destination.
    /// </summary>
    public IReadOnlyList<TypeCollectionValueNodeDto>? Outputs { get; set; }

    /// <summary>
    /// Gets or sets the colour a console draws an option in (neutral, info, success, warning or error) when the option states one (FDW-2142); null otherwise.
    /// </summary>
    public string? Color { get; set; }

    /// <summary>Gets or sets the rank of an option that has a place in an order; higher is more urgent (FDW-2142); null otherwise.</summary>
    public int? Rank { get; set; }

    /// <summary>
    /// Gets or sets whether an alert about something of this kind stays until a person acknowledges it (FDW-2142); null for an option with no such rule.
    /// </summary>
    public bool? NeedsAcknowledgement { get; set; }

    /// <summary>
    /// Gets or sets whether a component kind is an action or a loop (FDW-2041): it moves no rows and has no nodes; null for an option that
    /// is not a component kind.
    /// </summary>
    public bool? IsAction { get; set; }

    /// <summary>
    /// Gets or sets whether a component kind is a loop, which runs the components that name it as their parent (FDW-2041); null for an
    /// option that is not a component kind.
    /// </summary>
    public bool? HoldsComponents { get; set; }

    /// <summary>
    /// Gets or sets whether a component kind is a decision (FDW-6134): it moves no rows and fires outputs, and a line that leaves one of its outputs means "run the component at its end
    /// when this output fired". A condition and a gate fire <c>true</c> and <c>false</c>; a switch fires the outcomes it states and, when it says so, <c>otherwise</c>; an Ask fires <c>go</c> and <c>asked</c> (FDW-6142). Null for an
    /// option that is not a component kind.
    /// </summary>
    public bool? IsDecision { get; set; }

    /// <summary>
    /// Gets or sets the text a client puts between the stated settings that summarise a component kind (RUI-547), in the order the kind lists them;
    /// null for a kind that has fewer than two such settings and for an option that is not a component kind.
    /// </summary>
    public string? SummarySeparator { get; set; }

    /// <summary>
    /// Gets or sets whether a way of combining a data set's sources takes more than one source (FDW-8068); null for an option that is not such a way.
    /// The save rules refuse a data set of several sources that states one that does not.
    /// </summary>
    public bool? AllowsMultipleSources { get; set; }

    /// <summary>
    /// Gets or sets whether a way of combining a data set's sources is made of joins (FDW-8068); null for an option that is not such a way. The save
    /// rules refuse a way of several sources that requires joins when the data set has none, and one that does not when it has any.
    /// </summary>
    public bool? RequiresJoins { get; set; }

    /// <summary>
    /// Gets or sets whether a join type matches column pairs (FDW-8068); null for an option that is not a join type. The save rules require at least
    /// one pair of a join whose type joins sources and requires them, and refuse any pair on one whose type joins sources and does not.
    /// </summary>
    public bool? RequiresConditions { get; set; }

    /// <summary>
    /// Gets or sets whether a join type joins two sources, on column pairs or every row with every row (FDW-8068); null for an option that is not a
    /// join type. The save rules refuse a join of a data set whose type does not.
    /// </summary>
    public bool? JoinsSources { get; set; }

    /// <summary>
    /// Gets or sets whether a data set key may have this key type (FDW-8042); null for an option that is not a key type. The data set create and
    /// update routes and the data set builder refuse any key type whose value is not true; the provider's save does not yet (FDW-8092).
    /// </summary>
    public bool? AllowsDataSetKey { get; set; }

    /// <summary>
    /// Gets or sets whether a note of this kind is a question that can be marked answered (FDW-9047); null for an option that is not a note kind. The note
    /// routes refuse to mark answered a note whose kind does not state it, so a console offers the answer control only where this is true.
    /// </summary>
    public bool? CanBeAnswered { get; set; }

    /// <summary>
    /// Gets or sets whether a note of this kind answers another note and so names it as its parent (FDW-9047); null for an option that is not a note kind. The
    /// note create route refuses a note of such a kind with no parent and a note of another kind with one, so a console asks for the parent only where this is true.
    /// </summary>
    public bool? NeedsParent { get; set; }

    /// <summary>
    /// Gets or sets whether a workspace of this kind holds work in development (FDW-9069); null for an option that is not a workspace kind. A promotion moves
    /// items out of a workspace that does, so a console offers Promote only from one whose value is true.
    /// </summary>
    public bool? HoldsDevelopmentWork { get; set; }

    /// <summary>
    /// Gets or sets whether a workspace of this kind accepts finished things promoted into it (FDW-9069); null for an option that is not a workspace kind. A
    /// console lists as targets only the workspaces whose kind states true.
    /// </summary>
    public bool? AcceptsPromotions { get; set; }

    /// <summary>
    /// Gets or sets whether a promotion may move a resource of this kind (FDW-9069); null for an option that is not a workspace resource kind. A console
    /// offers to promote only the resources of a kind whose value is true.
    /// </summary>
    public bool? CanBePromoted { get; set; }

    /// <summary>
    /// Gets or sets the names of the component types a pipeline of this type takes (FDW-10371); null for an option that is not a graph pipeline type. A save refuses
    /// any other component, so a console's palette offers only these.
    /// </summary>
    public IReadOnlyList<string>? AdmittedComponentTypes { get; set; }
}
