#if !NET11_0_OR_GREATER
namespace System.Runtime.CompilerServices;

/// <summary>
/// Marks a type as a union, for the compiler (FDW-8210). The runtime has this type from .NET 11; this is the copy for the frameworks below it.
/// </summary>
/// <remarks>
/// Why public: a consumer's compiler reads the attribute from another assembly, which an internal type does not allow. This is the only copy
/// in FDW. The net11.0 build forwards the type to the runtime (<c>UnionTypeForwards.cs</c>), so an assembly compiled against this copy
/// loads the runtime's type there.
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false)]
public sealed class UnionAttribute : Attribute
{
}
#endif
