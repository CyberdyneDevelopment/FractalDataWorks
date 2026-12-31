using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace Fdw.ResultCodeReport;

/// <summary>A project a run analyses, and the files whose diagnostics are taken from it (FDW-10158).</summary>
/// <param name="Id">The project.</param>
/// <param name="Files">The paths of the files, all in the include folders.</param>
public sealed record AnalysedProject(ProjectId Id, IReadOnlySet<string> Files);
