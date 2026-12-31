using System.Runtime.CompilerServices;
using Fdw.UI.Pipelines.Clients.Models;

// Point is in Fdw.UI.Abstractions (FDW-5470); an assembly compiled against this one still finds it.
[assembly: TypeForwardedTo(typeof(Point))]
