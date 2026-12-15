using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Operations.Configuration;

/// <summary>
/// One rule of an evaluation (FDW-3936): a criteria over the reported values and the consequence that fires when it holds. Child of the evaluation (workflow.Evaluation, by its Id; FDW-9499). The
/// criteria are its filter groups (a tree with one root) and the notification rules a Notify consequence sends are its notifications; both are child rows.
/// </summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Operations")]
public sealed partial class EvaluationRuleConfiguration : IGenericConfiguration
{
    /// <summary>Gets or sets the unique identifier.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the place of the rule in the evaluation, counted from 1. Rules are judged in this order.</summary>
    public int Ordinal { get; set; }

    /// <summary>Gets or sets the Id of the policy the rule fires (FDW-9493): what happens when its criteria hold. Required.</summary>
    public Guid PolicyId { get; set; }

    /// <summary>Gets or sets every group of the criteria tree, flat: the one with no ParentGroupId is the root.</summary>
    public IList<EvaluationFilterGroupConfiguration> FilterGroups { get; set; } = [];
}
