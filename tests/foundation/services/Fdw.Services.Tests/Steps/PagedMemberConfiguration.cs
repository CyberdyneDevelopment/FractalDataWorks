using System;

namespace Fdw.Services.Tests.Steps;

/// <summary>The record of one member of the domain DomainMemberPage.feature pages.</summary>
public sealed class PagedMemberConfiguration : IPagedMemberConfiguration
{
    /// <inheritdoc />
    public Guid Id { get; set; }

    /// <inheritdoc />
    public string Name { get; set; } = string.Empty;

    /// <inheritdoc />
    public string Domain { get; set; } = string.Empty;

    /// <inheritdoc />
    public string Implementation { get; set; } = string.Empty;

    /// <inheritdoc />
    public string? Description { get; set; }
}
