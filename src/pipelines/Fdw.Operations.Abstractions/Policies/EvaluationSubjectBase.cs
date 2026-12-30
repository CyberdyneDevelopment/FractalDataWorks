using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Collections;
using Fdw.Operations.Abstractions.Evaluations;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>Base class for the options of <see cref="EvaluationSubjects"/> (FDW-9493), using the CRTP pattern.</summary>
public abstract class EvaluationSubjectBase : TypeOptionBase<EvaluationSubjectBase>, IEvaluationSubjectType
{
    private readonly IReadOnlyList<string> _attachesAt;

    /// <summary>Initializes a new instance of the <see cref="EvaluationSubjectBase"/> class.</summary>
    /// <param name="name">The option name.</param>
    /// <param name="description">What the subject is, as the console shows it.</param>
    /// <param name="carriesRun">Whether the subject carries the run its values were measured in.</param>
    /// <param name="attachesAt">The names of the <see cref="EvaluationSubjectKinds"/> options an evaluation of this subject is attached to.</param>
    /// <param name="recordType">The record a subject of this option is reported as (FDW-9499).</param>
    /// <param name="facts">The facts the record carries, by the name its <c>Facts</c> gives each (FDW-9499).</param>
    protected EvaluationSubjectBase(string name, string description, bool carriesRun, IReadOnlyList<string> attachesAt, Type recordType, IReadOnlyList<EvaluationField> facts)
        : base(name, name, description, "EvaluationSubjects")
    {
        CarriesRun = carriesRun;
        _attachesAt = attachesAt;
        RecordType = recordType;
        Facts = facts;
    }

    /// <inheritdoc/>
    public IReadOnlyList<IEvaluationSubjectKind> AttachesAt => [.. _attachesAt.Select(EvaluationSubjectKinds.ByName)];

    /// <inheritdoc/>
    public bool CarriesRun { get; }

    /// <inheritdoc/>
    public Type RecordType { get; }

    /// <inheritdoc/>
    public IReadOnlyList<EvaluationField> Facts { get; }
}
