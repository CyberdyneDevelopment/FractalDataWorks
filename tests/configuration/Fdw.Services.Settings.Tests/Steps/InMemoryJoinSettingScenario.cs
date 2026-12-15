using Fdw.Results;
using Moq;

namespace Fdw.Services.Settings.Tests.Steps;

/// <summary>What one scenario of InMemoryJoinSetting.feature holds between its steps: the server's settings, the answer, and whether the host declared a value.</summary>
internal sealed class InMemoryJoinSettingScenario
{
    /// <summary>Gets or sets the server settings the policy reads.</summary>
    public Mock<IServerSettingConfigurationProvider>? Settings { get; set; }

    /// <summary>Gets or sets what the policy answered.</summary>
    public IGenericResult<bool>? Answer { get; set; }

    /// <summary>Gets or sets a value indicating whether the scenario changed the declared value, which is put back after it.</summary>
    public bool HostDeclared { get; set; }
}
