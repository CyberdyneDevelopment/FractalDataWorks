using System;

namespace Fdw.Services.Data;

/// <summary>
/// What the configuration gateway keeps for one caller: the partition its entries are keyed under, the longest one may be replayed,
/// and whether a read that found nothing is kept.
/// </summary>
/// <param name="Partition">The caller's cache partition, as the connection kind states it.</param>
/// <param name="Ceiling">The longest a cached answer may be shown to the caller.</param>
/// <param name="KeepsEmptyReads">Whether a read of the caller's that found nothing may be kept.</param>
internal sealed record CallerScope(string Partition, TimeSpan Ceiling, bool KeepsEmptyReads);
