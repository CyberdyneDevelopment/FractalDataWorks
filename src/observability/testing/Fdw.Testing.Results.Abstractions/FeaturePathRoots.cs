namespace Fdw.Testing.Results.Abstractions;

/// <summary>
/// What a runner's feature file paths are relative to (FDW-9685), so each can be made repo-relative before its place is hashed. Runners write
/// a feature file's path as they see it: Reqnroll relative to the test project, others absolute, some with backslashes or as a <c>file:</c>
/// URI. Both values are stated by whoever hands the file over; neither is guessed.
/// </summary>
public sealed class FeaturePathRoots
{
    /// <summary>
    /// Gets the repository folder a relative path is relative to, repo-relative (public/tests/Fdw.Data.Options.Tests); <c>string.Empty</c>
    /// when the runner writes paths relative to the repository's root.
    /// </summary>
    public required string RelativeTo { get; init; }

    /// <summary>
    /// Gets the folder the repository was checked out to on the runner's machine, as that machine writes it (C:\build\fdw, /builds/fdw). An
    /// absolute path is made relative to it. None when the runner writes no absolute path: an absolute path then refuses the run, stating it.
    /// </summary>
    public string? CheckoutRoot { get; init; }
}
