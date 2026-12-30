using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>What a set of values is about, as a policy is handed it when its rule fires (FDW-9493).</summary>
public interface IEvaluationSubject
{
    /// <summary>Gets the kind of thing the subject is: where its evaluations are attached.</summary>
    IEvaluationSubjectKind Kind { get; }

    /// <summary>Gets the subject's Id in its domain table.</summary>
    Guid SubjectId { get; }

    /// <summary>Gets the subject's name; a component is "pipeline/component".</summary>
    string Name { get; }

    /// <summary>Gets the tenant the subject belongs to.</summary>
    Guid TenantId { get; }

    /// <summary>Gets the run the values were measured in, for a subject that carries one; none otherwise.</summary>
    Guid? RunId { get; }

    /// <summary>Gets when the values were measured.</summary>
    DateTimeOffset At { get; }

    /// <summary>Gets the option of <see cref="EvaluationSubjects"/> the subject is (FDW-9499): an evaluation whose type does not judge it is not judged.</summary>
    IEvaluationSubjectType SubjectType { get; }

    /// <summary>Gets the subject's facts by the names its option declares (FDW-9499); a fact the subject could not report is present and null.</summary>
    IReadOnlyDictionary<string, object?> Facts { get; }
}
