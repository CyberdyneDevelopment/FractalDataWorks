using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions.Creation;

namespace Fdw.Services.Tests.Creation;

// A part that writes what is asked of it to one list, and fails or is cancelled where the test says.
internal sealed class RecordedPart(string part, int order, List<string> calls, bool allows = true, bool makes = true, bool removes = true, string? cancelledAt = null) : ICreatedWith<RecordedRequest>
{
    public string Part => part;

    public int Order => order;

    public bool SawALiveToken { get; private set; }

    public Task<Result> Check(RecordedRequest request, CancellationToken cancellationToken = default) => Answer("check", allows);

    public Task<Result> Make(RecordedRequest request, Guid createdId, CancellationToken cancellationToken = default)
    {
        SawALiveToken |= cancellationToken.CanBeCanceled;
        return Answer("make", makes);
    }

    public Task<Result> Remove(RecordedRequest request, Guid createdId, CancellationToken cancellationToken = default)
    {
        SawALiveToken |= cancellationToken.CanBeCanceled;
        return Answer("remove", removes);
    }

    private Task<Result> Answer(string what, bool succeeds)
    {
        calls.Add($"{what} {part}");
        if (string.Equals(what, cancelledAt, StringComparison.Ordinal))
            return Task.FromResult(Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult());

        return Task.FromResult<Result>(succeeds ? Result.Succeeded() : Failure.From(new GenericMessage($"{part} would not {what}")));
    }
}
