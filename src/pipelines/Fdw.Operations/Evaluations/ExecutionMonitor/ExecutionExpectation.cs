using System;

namespace Fdw.Operations.Evaluations.ExecutionMonitor;

/// <summary>The run time an ExecutionMonitor expects of a subject's runs (FDW-9502), with the ended runs it was read from.</summary>
/// <param name="RunTime">The expected run time; none when the evaluation states no run limit.</param>
/// <param name="Runs">How many ended runs were read; zero for a Stated source.</param>
/// <param name="Needed">How many ended runs the source needs; zero for a Stated source.</param>
public sealed record ExecutionExpectation(TimeSpan? RunTime, int Runs, int Needed)
{
    /// <summary>Gets a value indicating whether fewer runs have ended than the source needs.</summary>
    public bool TooShort => Runs < Needed;
}
