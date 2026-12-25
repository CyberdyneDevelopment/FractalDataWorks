using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions.Creation;

namespace Fdw.Services.Tests.Creation;

// A part that writes what is asked of it to one list, and fails where the test says.
internal sealed class RecordedPart(string part, int order, List<string> calls, bool allows = true, bool makes = true, bool removes = true) : ICreatedWith<RecordedRequest>
{
    public string Part => part;

    public int Order => order;

    public bool SawALiveToken { get; private set; }

    public Task<IGenericResult> Check(RecordedRequest request, CancellationToken cancellationToken = default) => Answer("check", allows);

    public Task<IGenericResult> Make(RecordedRequest request, Guid createdId, CancellationToken cancellationToken = default)
    {
        SawALiveToken |= cancellationToken.CanBeCanceled;
        return Answer("make", makes);
    }

    public Task<IGenericResult> Remove(RecordedRequest request, Guid createdId, CancellationToken cancellationToken = default)
    {
        SawALiveToken |= cancellationToken.CanBeCanceled;
        return Answer("remove", removes);
    }

    private Task<IGenericResult> Answer(string what, bool succeeds)
    {
        calls.Add($"{what} {part}");
        return Task.FromResult<IGenericResult>(succeeds ? GenericResult.Success() : GenericResult.Failure(new GenericMessage($"{part} would not {what}")));
    }
}
