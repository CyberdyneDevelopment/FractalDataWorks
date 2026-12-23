using Fdw.Collections;

namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>How a row count is compared with the count a step states (FDW-9686): exactly, at least or at most.</summary>
public interface IDataTestRowCountComparison : ITypeOption<int, IDataTestRowCountComparison>
{
    /// <summary>Gets the words a step writes for this comparison, as "at least".</summary>
    string Words { get; }

    /// <summary>Whether <paramref name="actual"/> rows satisfy the comparison with <paramref name="expected"/>.</summary>
    /// <param name="actual">The rows counted.</param>
    /// <param name="expected">The count the step states.</param>
    /// <returns><see langword="true"/> when the count holds.</returns>
    bool Holds(long actual, long expected);
}
