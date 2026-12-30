namespace Fdw.Services.Notifications.Abstractions.Tests.Steps;

/// <summary>A channel that states only its name and description, so the base class's own defaults show.</summary>
internal sealed class TestChannel : NotificationChannelBase
{
    public TestChannel(string name, string description)
        : base(name, description)
    {
    }
}
