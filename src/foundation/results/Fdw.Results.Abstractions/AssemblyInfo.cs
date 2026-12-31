using System.Runtime.CompilerServices;

// The friend is the assembly that declares the cancelled status (ResultStatusBase's private protected constructor): Fdw.Abstractions since
// FDW-8476, which moved the result statuses there with the unions.
[assembly: InternalsVisibleTo("Fdw.Abstractions")]
