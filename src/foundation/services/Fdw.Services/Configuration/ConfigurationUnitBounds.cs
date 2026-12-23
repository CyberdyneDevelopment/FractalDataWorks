using Fdw.Data.Abstractions;

namespace Fdw.Services.Configuration;

/// <summary>The scope a unit of work's writes of one domain stay in (FDW-10410).</summary>
/// <param name="Domain">The provider whose writes are held to it. Another domain's writes in the unit are not.</param>
/// <param name="Scope">The scope.</param>
/// <param name="Members">The condition a member in the scope meets.</param>
internal sealed record ConfigurationUnitBounds(object Domain, ConfigurationScopeBase Scope, IFilterNode Members);
