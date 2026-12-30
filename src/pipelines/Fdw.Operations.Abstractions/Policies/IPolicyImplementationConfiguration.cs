using Fdw.Configuration;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>The configuration of a policy of one type (FDW-9493): the domain row's Id, Name and type, and what the type carries.</summary>
public interface IPolicyImplementationConfiguration : IImplementationConfiguration
{
    /// <summary>Gets or sets what the policy is for; kept in the descriptions table.</summary>
    string? Description { get; set; }
}
