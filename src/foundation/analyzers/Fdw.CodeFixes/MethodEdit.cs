using System.Collections.Generic;
using System.Linq;

namespace Fdw.CodeFixes;

/// <summary>
/// What the fix does to one method's declared list: the codes to add to the list it has, or the list to give it when it has none
/// (FDW-5478).
/// </summary>
/// <remarks>
/// Why one object per method: many diagnostics of one method want to edit the same attribute, and two edits made one per diagnostic
/// would each start from the method as it was. The fix collects every diagnostic of a method here and writes the list once.
/// </remarks>
internal sealed class MethodEdit
{
    private ResultCodeRanges _extend = ResultCodeRanges.Empty;

    /// <summary>Gets the list to give a method that declares none; <see langword="null"/> when the method has a list.</summary>
    public ResultCodeRanges? Create { get; private set; }

    /// <summary>Gets the codes to write: the list to create, or the codes to add; <see langword="null"/> when there is nothing to write.</summary>
    public ResultCodeRanges? Codes => Create ?? (_extend.IsEmpty ? null : _extend);

    /// <summary>Gets the names of the parameters to declare in <c>[ReturnsCodesOfArgument]</c> beside the list (FDW-5881).</summary>
    public List<string> Names { get; } = [];

    /// <summary>Adds the names of parameters whose arguments the method returns the codes of.</summary>
    /// <param name="names">The parameter names.</param>
    public void AddNames(IEnumerable<string> names)
    {
        Names.AddRange(names.Where(name => !Names.Contains(name, System.StringComparer.Ordinal)));
    }

    /// <summary>Adds codes that the method's own list lacks.</summary>
    /// <param name="codes">The codes.</param>
    public void AddMissing(ResultCodeRanges codes)
    {
        _extend = _extend.Union(codes);
    }

    /// <summary>Gives the method the list <paramref name="codes"/>, the codes it returns.</summary>
    /// <param name="codes">The codes; empty for a method that returns no failure.</param>
    public void AddCreate(ResultCodeRanges codes)
    {
        Create = Create is null ? codes : Create.Union(codes);
    }
}
