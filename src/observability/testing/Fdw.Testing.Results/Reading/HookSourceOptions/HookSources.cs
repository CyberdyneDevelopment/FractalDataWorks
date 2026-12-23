using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Testing.Results.Reading.HookSourceOptions;

/// <summary>
/// The forms a hook's source reference takes in Cucumber Messages (FDW-9685): a deciding hook is labelled with its kind and the form its reference
/// holds (<c>BEFORE_TEST_CASE hook &lt;class&gt;.&lt;method&gt;</c> or <c>&lt;file&gt;:&lt;line&gt;</c>). A reference that holds none refuses the file.
/// </summary>
[TypeCollection(typeof(HookSourceBase), typeof(IHookSource), typeof(HookSources))]
[ExcludeFromCodeCoverage]
public abstract partial class HookSources : TypeCollectionBase<HookSourceBase, IHookSource>
{
}
