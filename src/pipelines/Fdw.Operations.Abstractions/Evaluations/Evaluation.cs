using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.Policies;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// An evaluation as it is read (FDW-9499): its domain row, its type, the evaluator its type built from its configuration, and its rules, each a condition on the values the
/// evaluator measures and the policy that acts when it holds. Every rule that matches fires, in the order they are stated.
/// </summary>
/// <typeparam name="TSubject">The subjects it judges.</typeparam>
public sealed class Evaluation<TSubject>
    where TSubject : IEvaluationSubject
{
    /// <summary>Initializes a new instance of the <see cref="Evaluation{TSubject}"/> class.</summary>
    /// <param name="id">The evaluation's durable Id.</param>
    /// <param name="name">The evaluation name.</param>
    /// <param name="type">The evaluation type.</param>
    /// <param name="isEnabled">Whether it is judged at all.</param>
    /// <param name="firesOnEntry">Whether a rule fires only as its criteria start to hold.</param>
    /// <param name="rules">The rules, in the order they are judged.</param>
    /// <param name="evaluator">The evaluator its type built from its configuration.</param>
    public Evaluation(Guid id, string name, IEvaluationType type, bool isEnabled, bool firesOnEntry, IReadOnlyList<EvaluationRule> rules, IEvaluator<TSubject> evaluator)
    {
        Id = id;
        Name = name;
        Type = type;
        IsEnabled = isEnabled;
        FiresOnEntry = firesOnEntry;
        Rules = rules;
        Evaluator = evaluator;
    }

    /// <summary>Gets the evaluation's durable Id: the one its links, its entries and its judgments are kept by.</summary>
    public Guid Id { get; }

    /// <summary>Gets the evaluation name.</summary>
    public string Name { get; }

    /// <summary>Gets the evaluation type.</summary>
    public IEvaluationType Type { get; }

    /// <summary>Gets a value indicating whether the evaluation is judged at all.</summary>
    public bool IsEnabled { get; }

    /// <summary>
    /// Gets a value indicating whether a rule fires only when its criteria start to hold, and again only after they have stopped holding. When false it fires on every
    /// judgment that matches.
    /// </summary>
    public bool FiresOnEntry { get; }

    /// <summary>Gets the rules in the order they are judged.</summary>
    public IReadOnlyList<EvaluationRule> Rules { get; }

    /// <summary>Gets the evaluator its type built from its configuration.</summary>
    public IEvaluator<TSubject> Evaluator { get; }
}
