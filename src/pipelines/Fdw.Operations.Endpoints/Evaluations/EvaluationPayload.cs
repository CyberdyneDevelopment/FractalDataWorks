using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>An evaluation (FDW-3948): what it is called, its type, whether it is judged, and its rules in the order they are judged. It is the body of a create and a replace and the answer of a read.</summary>
public sealed class EvaluationPayload
{
    /// <summary>Gets or sets the evaluation's Id, in an answer; the server chooses it, so a request states none.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the name, unique in a tenant. A route supplies it for a read, a replace and a delete.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets what the evaluation is for.</summary>
    public string? Description { get; set; }

    /// <summary>Gets or sets the evaluation type, the name of an option of EvaluationTypes. It says which subjects the evaluation judges, what its configuration takes and which values a rule may name.</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether the evaluation is judged. A request states it: none is assumed.</summary>
    public bool? IsEnabled { get; set; }

    /// <summary>Gets or sets a value indicating whether a rule fires only when its criteria start to hold, and again only after they stopped holding; false fires on every report that matches. A request states it: none is assumed.</summary>
    public bool? FiresOnEntry { get; set; }

    /// <summary>
    /// Gets or sets the type's own members of the configuration (FDW-9546), each one GET /evaluations/types lists under the type's configurationFields, by its name: for
    /// PipelineRun <c>{"outcomes":["Failed"]}</c>. A type with none takes none. The type reads it, and refuses a member it does not take, a required one left out or a value of
    /// the wrong kind (EvaluationConfigurationInvalid).
    /// </summary>
    public JsonElement Configuration { get; set; }

    /// <summary>Gets or sets the rules, judged in this order.</summary>
    public IReadOnlyList<EvaluationRulePayload> Rules { get; set; } = [];
}
