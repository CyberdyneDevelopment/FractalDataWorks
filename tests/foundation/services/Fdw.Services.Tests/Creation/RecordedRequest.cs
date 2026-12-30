using System.Collections.Generic;
using Fdw.Services.Abstractions.Creation;

namespace Fdw.Services.Tests.Creation;

internal sealed record RecordedRequest(params string[] Asked) : ICreationRequest
{
    public IReadOnlyList<string> Parts => Asked;
}
