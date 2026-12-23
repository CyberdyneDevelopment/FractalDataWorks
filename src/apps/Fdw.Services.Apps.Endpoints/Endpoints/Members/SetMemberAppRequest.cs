namespace Fdw.Services.Apps.Endpoints;

/// <summary>Puts a thing in an app or takes it out of one (FDW-10001).</summary>
public sealed class SetMemberAppRequest : MemberAppsRequest
{
    /// <summary>Gets or sets the app's name or its slug, from the route.</summary>
    public string App { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the thing is in the app from now on. A request that does not state it is refused.</summary>
    public bool? Enabled { get; set; }
}
