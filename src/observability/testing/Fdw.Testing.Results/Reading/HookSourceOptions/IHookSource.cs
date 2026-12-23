using System.Text.Json;
using Fdw.Collections;

namespace Fdw.Testing.Results.Reading.HookSourceOptions;

/// <summary>
/// A form a hook's source reference takes in Cucumber Messages (FDW-9685): a method, a stack frame, or a file and line. A reference holds one
/// of them, and the hook is labelled with it.
/// </summary>
public interface IHookSource : ITypeOption<int, HookSourceBase>
{
    /// <summary>Reads the hook's source in words, when the reference holds this form.</summary>
    /// <param name="reference">The hook's <c>sourceReference</c> object.</param>
    /// <returns>The source as a person reads it; none when the reference does not hold this form.</returns>
    string? Source(JsonElement reference);
}
