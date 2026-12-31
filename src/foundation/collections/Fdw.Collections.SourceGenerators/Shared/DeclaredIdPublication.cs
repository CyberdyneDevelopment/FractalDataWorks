namespace Fdw.Collections.SourceGenerators.Shared;

/// <summary>
/// What the generator found in one compilation: the text of the file to emit, or that it cannot emit one (FDW-5893).
/// </summary>
/// <remarks>
/// Why the whole file's text and not the options: a record struct of strings compares by value, so an unchanged assembly gives an equal
/// publication and Roslyn serves the output from its cache. A list of options would compare by reference and rebuild on every edit.
/// </remarks>
/// <param name="AssemblyName">The assembly the options are declared in.</param>
/// <param name="OptionCount">How many options would be published.</param>
/// <param name="AttributeAvailable">Whether the compilation can see <c>DeclaredTypeOptionIdAttribute</c>.</param>
/// <param name="Source">The text of the file, or <see langword="null"/> where there is nothing to publish or no attribute to publish with.</param>
internal readonly record struct DeclaredIdPublication(
    string AssemblyName,
    int OptionCount,
    bool AttributeAvailable,
    string? Source);
