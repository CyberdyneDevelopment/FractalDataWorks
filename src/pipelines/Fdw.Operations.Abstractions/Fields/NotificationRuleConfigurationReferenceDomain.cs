using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Fields;

/// <summary>A notification rule, by its Id.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ConfigurationReferenceDomains), "NotificationRule")]
public sealed class NotificationRuleConfigurationReferenceDomain : ConfigurationReferenceDomainBase
{
    /// <summary>Initializes a new instance of the <see cref="NotificationRuleConfigurationReferenceDomain"/> class.</summary>
    public NotificationRuleConfigurationReferenceDomain()
        : base("NotificationRule", "A notification rule, by its Id.", "/notifications/rules")
    {
    }
}
