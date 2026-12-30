using System;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Collections;

namespace Fdw.Operations.Evaluations.ScheduleFails;

/// <summary>The ServerScheduleFails evaluation type (FDW-9494). How many fires in a row of any one schedule of the tenant failed to start a run.</summary>
[Implementation(typeof(EvaluationTypes), "ServerScheduleFails")]
public sealed class ServerScheduleFailsEvaluationType
    : EvaluationTypeOptionBase<ScheduleFireAttempt, FailedFiresEvaluator<ServerScheduleFailsEvaluationConfiguration>, ServerScheduleFailsEvaluatorFactory, ServerScheduleFailsEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="ServerScheduleFailsEvaluationType"/> class.</summary>
    public ServerScheduleFailsEvaluationType()
        : base(
            "ServerScheduleFails",
            "Failed fires on the server",
            "How many fires in a row of any one schedule of the tenant failed to start a run.",
            judges: ["ScheduleFire"],
            fields: FailedFiresEvaluator<ServerScheduleFailsEvaluationConfiguration>.Fields,
            configurationFields: [])
    {
    }

    /// <inheritdoc/>
    /// <remarks>Attached at Server only.</remarks>
    public override bool CanAttachAt(IEvaluationSubjectKind kind) => string.Equals(kind.Name, "Server", StringComparison.Ordinal);
}
