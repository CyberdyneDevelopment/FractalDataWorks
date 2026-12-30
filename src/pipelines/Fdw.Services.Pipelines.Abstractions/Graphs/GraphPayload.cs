using System.Collections.Generic;
using Fdw.Services.Pipelines.Clients.Abstractions;

namespace Fdw.Services.Pipelines.Clients.Abstractions;

/// <summary>
/// A graph pipeline as the API states it (FDW-1396, FDW-1403): the request that saves one and the response that reads one.
/// </summary>
/// <remarks>
/// One shape for both. A component's <c>settings</c> are named as the component catalogue names them
/// (<c>GET /type-collections/ComponentTypes/values</c>), actions and loops included, so a new kind needs no change here.
/// </remarks>
public class GraphPayload
{
    /// <summary>Gets or sets the pipeline's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the organization the pipeline belongs to (FDW-4573). On a create it names the organization; left out, the organization the caller acts in is used, and a caller
    /// who acts in none is refused. On an update it must be the organization the pipeline already belongs to, or left out. A read shows it.
    /// </summary>
    public System.Guid? OrgId { get; set; }

    /// <summary>Gets or sets what the pipeline is for.</summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the pipeline's implementation, its type (<c>Graph</c>, <c>Interactive</c>, any pipeline type that saves a graph; FDW-6718). A create states it, and nothing stands in
    /// when it is left out. An update may leave it out (the stored type is kept) and is refused when it states another. A read shows it. A draft may leave it out, and its answer then says
    /// the requirements of the type were not judged.
    /// </summary>
    public string? Implementation { get; set; }

    /// <summary>Gets or sets the template of the key a run claims (FDW-6141); a type may allow it and no type requires it. Stored; not applied until the claim of FDW-6629.</summary>
    public string? ClaimKeyTemplate { get; set; }

    /// <summary>Gets or sets the name of the rule that says what a run found half-done after a restart does (FDW-6141); the Interactive type requires it.</summary>
    public string? HalfDoneRule { get; set; }

    /// <summary>Gets or sets the most seconds a run may take (FDW-6141); the Interactive type requires it, and it may not exceed the ceiling the settings state.</summary>
    public int? MaxRunSeconds { get; set; }

    /// <summary>Gets or sets the most steps a run may take (FDW-6141); the Interactive type requires it, and it may not exceed the ceiling the settings state.</summary>
    public int? MaxSteps { get; set; }

    /// <summary>Gets or sets whether the pipeline is enabled; a save states it.</summary>
    public bool? IsEnabled { get; set; }

    /// <summary>Gets or sets how many batches each link buffers; a save states it.</summary>
    public int? LinkCapacity { get; set; }

    /// <summary>
    /// Gets or sets whether a run of the pipeline waits until someone who holds <c>pipelines:approve</c> approves it (FDW-1937); omitted, it is
    /// false.
    /// </summary>
    public bool RequireApprovalToRun { get; set; }

    /// <summary>Gets or sets how many runs of the pipeline may run at once; a save states it (FDW-3117).</summary>
    public int? MaxParallelRuns { get; set; }

    /// <summary>Gets or sets what happens to a run triggered while that many are active, the name of an option of <c>OverflowBehaviors</c>; a save states it (FDW-3117).</summary>
    public string? OverflowBehavior { get; set; }

    /// <summary>Gets or sets the seconds a held run waits, for the <c>DelayedStart</c> behavior with a delay (FDW-3129).</summary>
    public int? DelayedStartSeconds { get; set; }

    /// <summary>Gets or sets the time of day (<c>HH:mm</c>) a held run joins the queue, for the <c>DelayedStart</c> behavior with a time of day (FDW-3129).</summary>
    public string? DelayedStartTimeOfDay { get; set; }

    /// <summary>Gets or sets the time zone the time of day is read in (FDW-3129).</summary>
    public string? DelayedStartTimeZoneId { get; set; }

    /// <summary>
    /// Gets or sets why the pipeline is disabled by its failure rule (FDW-3864); answered by a read, never read from a save. Null when the pipeline is enabled, states no rule, or its
    /// recent failures do not reach its threshold.
    /// </summary>
    public GraphDisabledByFailureRule? DisabledByFailureRule { get; set; }

    /// <summary>Gets or sets whether the pipeline is a template (FDW-3379): it is never triggered or scheduled, and a new pipeline is made from it.</summary>
    public bool IsTemplate { get; set; }

    /// <summary>Gets or sets the name of the template the pipeline was made from (FDW-3379); omitted when it was not made from one.</summary>
    public string? TemplateName { get; set; }

    /// <summary>Gets or sets the version of that template the pipeline was made from, the time the template was last changed (FDW-3379); omitted when it was not made from one.</summary>
    public System.DateTimeOffset? TemplateVersion { get; set; }

    /// <summary>Gets or sets the variables the graph declares, in scope in every component.</summary>
    public IList<GraphVariablePayload> Variables { get; set; } = [];

    /// <summary>Gets or sets the outputs the graph gives back to the pipeline that starts it (FDW-6136).</summary>
    public IList<GraphOutputPayload> Outputs { get; set; } = [];

    /// <summary>Gets or sets the parameters the graph declares at design time (FDW-1549).</summary>
    public IList<GraphParameterPayload> Parameters { get; set; } = [];

    /// <summary>
    /// Gets or sets the components of the pipeline, one list (FDW-2041): sources, transformations, joins, destinations, actions and loops. A
    /// component in the body of a loop names it as its <see cref="GraphComponentPayload.Parent"/>. The order the components run in is
    /// the stage each one states, not their place in the list.
    /// </summary>
    public IList<GraphComponentPayload> Components { get; set; } = [];

    /// <summary>Gets or sets the links between the components' nodes; both ends of a link have the same parent.</summary>
    public IList<GraphLinkPayload> Links { get; set; } = [];

    /// <summary>Gets or sets the outputs that are deliberately not linked: their rows are discarded.</summary>
    public IList<GraphNodePayload> Dropped { get; set; } = [];

    /// <summary>
    /// Gets or sets what an abstract pipeline says it will read and write (FDW-8724). A graph with no components is abstract and must state at least one of these to be
    /// saved: it cannot be started, and it becomes real, under the same Id, in the save that gives it components, which states none.
    /// </summary>
    public IList<GraphIntendedFlowPayload> IntendedFlows { get; set; } = [];

    /// <summary>Gets or sets whether the pipeline is abstract: it has no components (FDW-8724). Answered, never read from a request.</summary>
    public bool IsAbstract { get; set; }

    /// <summary>Gets or sets the workspace, by name, that owns the new pipeline (FDW-9475): its Owns row is written there in the same unit as the pipeline, and the default
    /// placement does not run. A workspace that is not there, is another tenant's, or that the caller may not add to refuses the create; it never falls back to the
    /// default workspace. <see langword="null"/> places it as before. Read on create only.</summary>
    public string? OwningWorkspace { get; set; }
}
