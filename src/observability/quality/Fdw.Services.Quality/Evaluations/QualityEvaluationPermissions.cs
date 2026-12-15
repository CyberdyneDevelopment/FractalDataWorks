using System.Collections.Generic;
using Fdw.Operations.Evaluations;
using Fdw.ServiceTypes;

namespace Fdw.Services.Quality.Evaluations;

/// <summary>The permissions the Quality evaluation types state (FDW-9867): a quality check is read, written and deleted with the quality rules' own permissions.</summary>
public static class QualityEvaluationPermissions
{
    /// <summary>Gets what each Quality type declares.</summary>
    public static IReadOnlyDictionary<string, object> Defaults { get; } = ServiceTypeDefaults.With(
        EvaluationPermissions.Defaults,
        (EvaluationPermissions.Read, "quality/rules:read"),
        (EvaluationPermissions.Write, "quality/rules:write"),
        (EvaluationPermissions.Delete, "quality/rules:delete"));
}
