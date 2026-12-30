using System;
using System.Collections.Generic;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>
/// A subject an evaluation judges (FDW-9493): what reports the values a rule's criteria read, such as a pipeline run or a schedule fire. A policy declares the subjects it can act
/// on, and a rule's policy must be able to act on the subject its evaluation judges.
/// </summary>
public interface IEvaluationSubjectType : ITypeOption<int, IEvaluationSubjectType>
{
    /// <summary>Gets the kinds of thing an evaluation that judges this subject is attached to (options of <see cref="EvaluationSubjectKinds"/>).</summary>
    IReadOnlyList<IEvaluationSubjectKind> AttachesAt { get; }

    /// <summary>Gets whether the subject carries the run its values were measured in, which a policy that acts on a run needs.</summary>
    bool CarriesRun { get; }

    /// <summary>Gets the record a subject of this kind is reported as, which carries its facts typed (FDW-9499).</summary>
    Type RecordType { get; }

    /// <summary>Gets the facts the record carries: what an evaluator of the subject can read, each with its kind of value and its unit (FDW-9499).</summary>
    IReadOnlyList<EvaluationField> Facts { get; }
}
