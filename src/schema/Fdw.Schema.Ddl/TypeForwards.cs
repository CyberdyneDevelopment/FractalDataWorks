using System.Runtime.CompilerServices;
using Fdw.Schema.Ddl;
using Fdw.Schema.Ddl.Commands;

// These types are in Fdw.Schema.Abstractions (FDW-5470); an assembly compiled against this one still finds them.
[assembly: TypeForwardedTo(typeof(IDdlGenerator))]
[assembly: TypeForwardedTo(typeof(DdlGenerationOptions))]
[assembly: TypeForwardedTo(typeof(IDdlCommand))]
[assembly: TypeForwardedTo(typeof(IDdlCommandType))]
[assembly: TypeForwardedTo(typeof(DdlCommandTypeBase))]
