namespace Fdw.ResultCodeReport;

/// <summary>One finding of the proof rule (FDW065): the file, the line and the message (FDW-6097).</summary>
/// <param name="File">The file.</param>
/// <param name="Line">The line, from 1.</param>
/// <param name="Message">The message.</param>
public readonly record struct RefreshFinding(string File, int Line, string Message);
