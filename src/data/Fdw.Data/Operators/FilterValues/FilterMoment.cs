using System;

namespace Fdw.Data;

/// <summary>A date and time a filter compares, and whether the value it was read from carries a time zone offset (FDW-10361).</summary>
/// <param name="Time">The UTC time when the value carries an offset; the date and time as written when it carries none.</param>
/// <param name="CarriesOffset">Whether the value carries an offset. Two moments compare only when both do or neither does.</param>
public readonly record struct FilterMoment(DateTime Time, bool CarriesOffset);
