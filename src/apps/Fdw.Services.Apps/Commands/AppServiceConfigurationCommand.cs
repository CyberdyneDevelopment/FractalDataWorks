using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Apps.Configuration;
using Fdw.Services.Configuration;

namespace Fdw.Services.Apps.Commands;

/// <summary>The configuration command of the <c>AppService</c> child rows of an app.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "AppService")]
public sealed class AppServiceConfigurationCommand : ConfigurationCommandBase<AppServiceConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="AppServiceConfigurationCommand"/> class.</summary>
    public AppServiceConfigurationCommand() : base("AppService") { }
}
