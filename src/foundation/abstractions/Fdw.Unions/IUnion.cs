#if !NET11_0_OR_GREATER
namespace System.Runtime.CompilerServices;

/// <summary>
/// What every union implements: the case it holds (FDW-8210). The runtime has this type from .NET 11; this is the copy for the frameworks
/// below it. <see cref="UnionAttribute"/> says why it is public and how the net11.0 build forwards it.
/// </summary>
public interface IUnion
{
    /// <summary>Gets the case the union holds; <see langword="null"/> for a <c>default</c> union, which holds none.</summary>
    object? Value { get; }
}
#endif
