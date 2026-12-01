using System;
using System.Collections.Generic;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// An evaluation of one type (FDW-3936): an ordered list of rules, each a condition on the values the type reports and the consequence that fires when it holds. For example
/// "consecutive failures at least 3: Alert; at least 5: DisablePipeline". Every rule that matches fires, in the order they are stated.
/// </summary>
/// <typeparam name="T">The evaluation type, which names the subject and the fields the rules may name.</typeparam>
public sealed class Evaluation<T> : IEvaluationDefinition
    where T : IEvaluation
{
    /// <summary>Initializes a new instance of the <see cref="Evaluation{T}"/> class.</summary>
    /// <param name="type">The evaluation type.</param>
    /// <param name="name">The evaluation name.</param>
    /// <param name="isEnabled">Whether it is judged at all.</param>
    /// <param name="firesOnEntry">Whether a rule fires only when its criteria start to hold.</param>
    /// <param name="parameters">The parameters it states, by name.</param>
    /// <param name="rules">The rules, in the order they are judged.</param>
    public Evaluation(T type, string name, bool isEnabled, bool firesOnEntry, IReadOnlyDictionary<string, object?> parameters, IReadOnlyList<EvaluationRule> rules)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("The value is required.", nameof(name));
        }
        Type = type ?? throw new ArgumentNullException(nameof(type));
        Name = name;
        IsEnabled = isEnabled;
        FiresOnEntry = firesOnEntry;
        Parameters = parameters;
        Rules = rules;
    }

    /// <summary>Gets the evaluation type.</summary>
    public T Type { get; }

    /// <inheritdoc/>
    public string Name { get; }

    /// <inheritdoc/>
    public bool IsEnabled { get; }

    /// <inheritdoc/>
    public bool FiresOnEntry { get; }

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Parameters { get; }

    /// <inheritdoc/>
    public IReadOnlyList<EvaluationRule> Rules { get; }

    IEvaluation IEvaluationDefinition.Type => Type;
}

/// <summary>
/// An evaluation set on one kind of subject, whose rules all fire one escalation action (FDW-7464). <c>Evaluation&lt;PipelineEvaluationSubjectKind, StopRunResultPolicy&gt;</c> is an evaluation of a pipeline
/// whose rules stop a run. It is the definition the evaluator already holds, seen with its subject and its action stated as types, so an evaluation of another kind of subject, or a rule that fires another action, cannot be
/// taken for it. It is made by <c>EvaluationDefinitions.As</c>, which checks both and refuses with the evaluation and the rule named; an evaluation that mixes actions (Alert at 3 failures, DisablePipeline at 5)
/// stays the untyped <see cref="IEvaluationDefinition"/>, as it is judged today.
/// </summary>
/// <typeparam name="TSubject">The kind of subject the evaluation is set on: an option of <c>EvaluationSubjectKinds</c> (a pipeline, a component, a schedule, the server, a connection or a data set).</typeparam>
/// <typeparam name="TPolicy">The escalation action every rule fires: an option of <c>ResultPolicies</c> (Alert, Notify, StopRun, DisablePipeline, DisableConnection, HoldNewRuns or PauseSchedule).</typeparam>
public sealed class Evaluation<TSubject, TPolicy> : IEvaluationDefinition
    where TSubject : IEvaluationSubjectKind
    where TPolicy : IResultPolicy
{
    private readonly IEvaluationDefinition _definition;

    /// <summary>Initializes a new instance of the <see cref="Evaluation{TSubject, TPolicy}"/> class. Use <c>EvaluationDefinitions.As</c>, which checks the definition against both type arguments first.</summary>
    /// <param name="definition">The definition, already checked to be of this subject kind and to fire this action in every rule.</param>
    /// <param name="subject">The kind of subject.</param>
    /// <param name="policy">The escalation action.</param>
    public Evaluation(IEvaluationDefinition definition, TSubject subject, TPolicy policy)
    {
        _definition = definition;
        Subject = subject ?? throw new ArgumentNullException(nameof(subject));
        Policy = policy ?? throw new ArgumentNullException(nameof(policy));
    }

    /// <summary>Gets the kind of subject the evaluation is set on.</summary>
    public TSubject Subject { get; }

    /// <summary>Gets the escalation action every rule fires.</summary>
    public TPolicy Policy { get; }

    /// <inheritdoc/>
    public string Name => _definition.Name;

    /// <inheritdoc/>
    public IEvaluation Type => _definition.Type;

    /// <inheritdoc/>
    public bool IsEnabled => _definition.IsEnabled;

    /// <inheritdoc/>
    public bool FiresOnEntry => _definition.FiresOnEntry;

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object?> Parameters => _definition.Parameters;

    /// <inheritdoc/>
    public IReadOnlyList<EvaluationRule> Rules => _definition.Rules;
}
