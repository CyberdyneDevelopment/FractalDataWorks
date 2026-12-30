using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Documents.Records.Abstractions;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>A step recorded through the route.</summary>
internal sealed record RequirementEventEntry(Guid Id, Guid RequirementId, string Outcome, DateTimeOffset At, string By, Guid? ByUserId, string? Comment)
    : IRequirementEvent;
