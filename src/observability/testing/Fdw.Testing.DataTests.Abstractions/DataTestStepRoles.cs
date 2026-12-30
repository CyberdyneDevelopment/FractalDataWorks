using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// The roles a data test step can have (FDW-9686): Context, Action and Outcome, the three roles of the Cucumber messages, and Conjunction, which
/// takes the keyword and role of the step before it. A keyword states its role, so the parsed document and its messages stay standard Gherkin.
/// </summary>
[TypeCollection(typeof(DataTestStepRoleBase), typeof(IDataTestStepRole), typeof(DataTestStepRoles))]
public abstract partial class DataTestStepRoles : TypeCollectionBase<DataTestStepRoleBase, IDataTestStepRole>
{
}
