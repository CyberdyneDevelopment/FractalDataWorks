using System;
using System.Collections.Generic;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>An event the flow reporter recorded: the item it is on, its type, its text and its data (FDW-1602).</summary>
internal sealed record RecordedFlowEvent(Guid ItemId, string Type, string? Message, IReadOnlyDictionary<string, object?>? Data);
