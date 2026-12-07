namespace Fdw.Results;

/// <summary>
/// The result-code name FDW083 judges, stood in for here so the probe needs no second package at a second version (FDW-9054). The rule reads a
/// call of <c>Fdw.Results.GenericResult.Failure</c> whose first parameter is an <c>IResultCode</c> and which takes no ILogger, by name; it does
/// not care which assembly they come from.
/// </summary>
internal interface IResultCode
{
}
