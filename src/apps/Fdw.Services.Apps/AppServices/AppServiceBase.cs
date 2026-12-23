using Fdw.Collections;

namespace Fdw.Services.Apps;

/// <summary>Base class for the services an app can be made of.</summary>
/// <remarks>
/// An app's row stores the option's name (<c>app.AppService.ServiceName</c>), so the name is the part of an option that must not change once an app lists it. The id is
/// derived from the option's type and is never stored.
/// </remarks>
public abstract class AppServiceBase : TypeOptionBase<AppServiceBase>, IAppService
{
    /// <summary>Initializes a new instance of the <see cref="AppServiceBase"/> class.</summary>
    /// <param name="name">The service's name. This is the value an app's row stores.</param>
    protected AppServiceBase(string name)
        : base(name)
    {
    }
}
