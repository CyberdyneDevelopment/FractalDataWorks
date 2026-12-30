using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Apps.Configuration;
using Fdw.Services.Configuration;

namespace Fdw.Services.Apps.Commands;

/// <summary>The configuration command of an app.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationCommands), "App")]
public sealed class AppConfigurationCommand : ConfigurationCommandBase<AppImplementationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="AppConfigurationCommand"/> class.</summary>
    public AppConfigurationCommand() : base("App") { }
}
