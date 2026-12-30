using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Apps;

/// <summary>Tags, and what carries them.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(AppServices), ServiceName)]
public sealed class TagAppService : AppServiceBase
{
    /// <summary>The service's name, which <c>app.AppService.ServiceName</c> stores.</summary>
    public const string ServiceName = "Tag";

    /// <summary>Initializes a new instance of the <see cref="TagAppService"/> class.</summary>
    public TagAppService()
        : base(ServiceName)
    {
    }
}
