using System;
using System.Text.Json;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>One rule of an evaluation (FDW-3948): a criteria over the values its subject reports, and the policy it fires when it holds.</summary>
public sealed class EvaluationRulePayload
{
    /// <summary>
    /// Gets or sets the criteria, in the filter form the data routes take: a group <c>{"logic":"And","nodes":[...]}</c> (or <c>"Or"</c>) of nodes, and <c>{"field":"rowsOut","operator":"LessThan","value":10}</c>
    /// for a condition. The field is one the evaluation type reports; the operator takes one scalar value, or none.
    /// </summary>
    public JsonElement Criteria { get; set; }

    /// <summary>Gets or sets the Id of the policy the rule fires when its criteria hold (FDW-9493). Required.</summary>
    public Guid PolicyId { get; set; }
}
