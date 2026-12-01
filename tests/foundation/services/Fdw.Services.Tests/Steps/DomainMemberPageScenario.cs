using System.Collections.Generic;
using Fdw.Results;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Tests.Steps;

/// <summary>What one scenario of DomainMemberPage.feature holds between its steps: the store, the answer of the read and the members it handed out.</summary>
internal sealed class DomainMemberPageScenario
{
    /// <summary>Gets the store the scenario reads.</summary>
    public MemberPageStore Store { get; } = new();

    /// <summary>Gets or sets what the read answered.</summary>
    public IGenericResult<ConfigurationPage<IPagedMemberConfiguration>>? Page { get; set; }

    /// <summary>Gets the members the page handed out.</summary>
    public List<IPagedMemberConfiguration> Members { get; } = [];
}
