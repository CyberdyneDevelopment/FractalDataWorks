using System.Runtime.CompilerServices;
using Fdw.Services.Data.Clients.Models;

// These types are in Fdw.Web.Clients.Abstractions (FDW-5470); an assembly compiled against this one still finds them.
[assembly: TypeForwardedTo(typeof(ColumnSchemaPayload))]
[assembly: TypeForwardedTo(typeof(DataPreviewRequestPayload))]
[assembly: TypeForwardedTo(typeof(DataPreviewResponsePayload))]
[assembly: TypeForwardedTo(typeof(DataSetFilterConditionPayload))]
