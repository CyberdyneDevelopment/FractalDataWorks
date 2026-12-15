using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Execution;

/// <summary>
/// The values of the server setting <c>ManualTriggerRecordsTenantOf</c> (FDW-8428): which tenant a person's manual trigger of a pipeline records its run in.
/// </summary>
[TypeCollection(typeof(RunTenantChoiceBase), typeof(IRunTenantChoice), typeof(RunTenantChoices))]
[ExcludeFromCodeCoverage]
public abstract partial class RunTenantChoices : TypeCollectionBase<RunTenantChoiceBase, IRunTenantChoice> { }
