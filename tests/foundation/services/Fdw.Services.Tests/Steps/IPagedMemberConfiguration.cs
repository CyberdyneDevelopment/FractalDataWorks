using Fdw.Configuration;

namespace Fdw.Services.Tests.Steps;

/// <summary>A member of the domain DomainMemberPage.feature pages: it has a description kept apart from its own row.</summary>
public interface IPagedMemberConfiguration : IImplementationConfiguration
{
    /// <summary>Gets or sets the member's description.</summary>
    string? Description { get; set; }
}
