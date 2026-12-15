using Fdw.Web.Endpoints.Contracts;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>What a caller states to list the held keys of their tenant (FDW-8012): the page and its size. The tenant is the caller's, never stated here.</summary>
public class ListPipelineKeyHoldsRequest : PaginatedRequest
{
}
