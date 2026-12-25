using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions.Creation;

namespace Fdw.Services.Multitenancy.Endpoints.Tests;

// Makes one part of a new tenant or organization by writing it to a list, and fails where the test says.
internal sealed class RecordedCreation<TRequest>(string part, int order, List<string> calls, bool makes = true) : ICreatedWith<TRequest>
    where TRequest : ICreationRequest
{
    public string Part => part;

    public int Order => order;

    public TRequest? Request { get; private set; }

    public Task<IGenericResult> Check(TRequest request, CancellationToken cancellationToken = default) => Task.FromResult<IGenericResult>(GenericResult.Success());

    public Task<IGenericResult> Make(TRequest request, Guid createdId, CancellationToken cancellationToken = default)
    {
        Request = request;
        calls.Add($"make {part}");
        return Task.FromResult<IGenericResult>(makes ? GenericResult.Success() : GenericResult.Failure(new GenericMessage($"{part} failed")));
    }

    public Task<IGenericResult> Remove(TRequest request, Guid createdId, CancellationToken cancellationToken = default)
    {
        calls.Add($"remove {part}");
        return Task.FromResult<IGenericResult>(GenericResult.Success());
    }
}
