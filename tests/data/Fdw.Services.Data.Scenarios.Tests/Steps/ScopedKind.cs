using System;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>A kind of thing that is scoped to apps and to an organization (FDW-10001).</summary>
/// <param name="Word">What the feature calls it.</param>
/// <param name="Route">The route its list, its record and its apps are under.</param>
/// <param name="CreateRoute">The route that makes one.</param>
/// <param name="Person">Who makes, changes and reads it.</param>
/// <param name="ListedByAnotherHost">
/// Whether the host that lists it is not the one that puts it in an app: the API host relays the pipeline list to the ETL host, which learns of a change by the cache-change
/// poll (CacheChangePoller, FDW-4782) and so may answer the list as it was until the next one.
/// </param>
internal sealed record ScopedKind(string Word, string Route, string CreateRoute, Permission Person, bool ListedByAnotherHost)
{
    private const string Routes = "/api/v1";

    /// <summary>The kind a step calls <paramref name="word"/>.</summary>
    internal static ScopedKind Of(string word) => word switch
    {
        "data set" => new(word, $"{Routes}/datasets", $"{Routes}/datasets", Permission.Write, ListedByAnotherHost: false),
        "connection" => new(word, $"{Routes}/connections", $"{Routes}/connections", Permission.Configure, ListedByAnotherHost: false),
        "pipeline" => new(word, $"{Routes}/pipelines", $"{Routes}/pipelines/graph", Permission.Lists, ListedByAnotherHost: true),
        _ => throw new ArgumentOutOfRangeException(nameof(word), word, "The scope scenarios know no such kind."),
    };
}
