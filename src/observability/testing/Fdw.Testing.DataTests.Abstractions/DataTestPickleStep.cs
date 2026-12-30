using Fdw.Messages;
using Fdw.Results;
using Io.Cucumber.Messages.Types;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>
/// One step of a pickle, bound (FDW-9686): either the typed step a keyword read it into, or Undefined with the reason. A conjunction (And, But,
/// <c>*</c>) is read by the keyword of the step before it, so <see cref="Keyword"/> and <see cref="Role"/> are that keyword's.
/// </summary>
public sealed class DataTestPickleStep
{
    private DataTestPickleStep(PickleStep pickleStep, string word, long line, IDataTestKeyword? keyword, IDataTestStep? step, IGenericMessage? reason)
    {
        PickleStep = pickleStep;
        Word = word;
        Line = line;
        Keyword = keyword;
        Step = step;
        Reason = reason;
    }

    /// <summary>Gets the Cucumber pickle step, its text with any Examples values put in.</summary>
    public PickleStep PickleStep { get; }

    /// <summary>Gets the word the step line begins with, as written.</summary>
    public string Word { get; }
    /// <summary>Gets the line of the feature text the step is written on, counted from 1.</summary>
    public long Line { get; }


    /// <summary>
    /// Gets the keyword whose grammar read the step, or refused it; <see langword="null"/> when no keyword reads its word, or it is a conjunction
    /// with no step before it.
    /// </summary>
    public IDataTestKeyword? Keyword { get; }

    /// <summary>Gets the step's role: its keyword's; <see langword="null"/> when it has no keyword.</summary>
    public IDataTestStepRole? Role => Keyword?.Role;

    /// <summary>Gets the typed step; <see langword="null"/> when the step is Undefined.</summary>
    public IDataTestStep? Step { get; }

    /// <summary>Gets why the step is Undefined; <see langword="null"/> when it is bound.</summary>
    public IGenericMessage? Reason { get; }

    /// <summary>Gets whether the step is Undefined: no keyword reads it, or its keyword's grammar refuses it.</summary>
    public bool IsUndefined => Step is null;

    /// <summary>A step a keyword read.</summary>
    /// <param name="pickleStep">The Cucumber pickle step.</param>
    /// <param name="word">The word the line begins with.</param>
    /// <param name="line">The line of the feature text.</param>
    /// <param name="keyword">The keyword that read it.</param>
    /// <param name="step">The typed step.</param>
    /// <returns>The bound step.</returns>
    public static DataTestPickleStep Bound(PickleStep pickleStep, string word, long line, IDataTestKeyword keyword, IDataTestStep step)
        => new(pickleStep, word, line, keyword, step, reason: null);

    /// <summary>A step a keyword was asked to read: bound when it did, Undefined with its reason when it did not.</summary>
    /// <param name="pickleStep">The Cucumber pickle step.</param>
    /// <param name="word">The word the line begins with.</param>
    /// <param name="line">The line of the feature text.</param>
    /// <param name="keyword">The keyword that was asked.</param>
    /// <param name="parsed">The keyword's answer.</param>
    /// <returns>The step.</returns>
    public static DataTestPickleStep Read(PickleStep pickleStep, string word, long line, IDataTestKeyword keyword, Result<IDataTestStep> parsed)
        => parsed.HasSucceeded(out var step) && step is not null
            ? Bound(pickleStep, word, line, keyword, step)
            : Undefined(pickleStep, word, line, keyword, parsed.NoValueReason());

    /// <summary>A step no keyword reads, or whose keyword's grammar refuses it.</summary>
    /// <param name="pickleStep">The Cucumber pickle step.</param>
    /// <param name="word">The word the line begins with.</param>
    /// <param name="line">The line of the feature text.</param>
    /// <param name="keyword">The keyword that refused it, or <see langword="null"/> when none reads it.</param>
    /// <param name="reason">Why it is Undefined.</param>
    /// <returns>The Undefined step.</returns>
    public static DataTestPickleStep Undefined(PickleStep pickleStep, string word, long line, IDataTestKeyword? keyword, IGenericMessage reason)
        => new(pickleStep, word, line, keyword, step: null, reason);
}
