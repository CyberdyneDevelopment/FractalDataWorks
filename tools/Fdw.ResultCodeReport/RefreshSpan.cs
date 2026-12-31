namespace Fdw.ResultCodeReport;

/// <summary>The lines of a member the run rewrote (FDW-6097).</summary>
/// <param name="File">The file.</param>
/// <param name="FirstLine">The first line, from 1.</param>
/// <param name="LastLine">The last line.</param>
public readonly record struct RefreshSpan(string File, int FirstLine, int LastLine);
