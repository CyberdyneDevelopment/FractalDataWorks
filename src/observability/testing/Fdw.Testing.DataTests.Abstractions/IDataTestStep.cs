namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// A data test step read into its typed shape by a keyword's grammar (FDW-9686). It holds what the step states and runs nothing: running a step is
/// the executor's (FDW-9688), and a source generator reads the same shape at compile time (FDW-9694).
/// </summary>
public interface IDataTestStep
{
}
