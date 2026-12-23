using Fdw.Collections;

namespace Fdw.Services.Apps;

/// <summary>A service an app can be made of: an option of <see cref="AppServices"/> (FDW-9993).</summary>
public interface IAppService : ITypeOption<int, AppServiceBase>
{
}
