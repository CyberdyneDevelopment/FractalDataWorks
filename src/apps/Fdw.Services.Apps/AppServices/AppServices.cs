using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Apps;

/// <summary>The services an app can be made of (FDW-9993).</summary>
/// <remarks>
/// The data management services are declared here. A package that adds another service declares its own option, so <c>app.AppService.ServiceName</c> has no CHECK
/// constraint: the set is the one the host's packages declare, which the database cannot know. An app that lists an option no package of the host declares is still read;
/// it is refused when it is saved.
/// </remarks>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(AppServiceBase), typeof(IAppService), typeof(AppServices))]
public abstract partial class AppServices : TypeCollectionBase<AppServiceBase, IAppService>
{
}
