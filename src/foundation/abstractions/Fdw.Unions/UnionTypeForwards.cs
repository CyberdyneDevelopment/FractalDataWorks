#if NET11_0_OR_GREATER
using System.Runtime.CompilerServices;

// Why: an assembly compiled against the netstandard2.0 build and using the union types refers to them in Fdw.Unions. On .NET 11 it loads this
// build, where they are the runtime's (FDW-8210). Without the forwards it fails to load them.
[assembly: TypeForwardedTo(typeof(UnionAttribute))]
[assembly: TypeForwardedTo(typeof(IUnion))]
#endif
