using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Commands;
using Fdw.Documents.Records.Abstractions.Definitions;
using Fdw.Documents.Records.Abstractions.Links;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Documents.Records.Tests.Scenarios;

/// <summary>What one DocumentLinkTargets.feature scenario holds (FDW-8979): the organization, the connection's answers, the owning domains' states, and the answer of the call.</summary>
internal sealed class DocumentLinkTargetsState
{
    public static readonly Guid Tenant = new("11111111-0000-0000-0000-000000000003");
    public static readonly Guid OtherTenant = new("11111111-0000-0000-0000-000000000004");
    public static readonly Guid Organization = new("44444444-0000-0000-0000-000000000001");

    private readonly Dictionary<string, Guid> _ids = [];

    /// <summary>The target kinds the organization's connection answers.</summary>
    public List<string> ConnectionKinds { get; } = [];

    /// <summary>Whether the connection finds the target it is asked about.</summary>
    public bool ConnectionFinds { get; set; }

    /// <summary>The stand-in for the owning domains' providers: what each says about a target, and what it was asked.</summary>
    public FakeCitedConfigurations Cited { get; } = new();

    /// <summary>The sources besides the one over the cited domains.</summary>
    public List<ILinkTargetSource> OtherSources { get; } = [];

    /// <summary>The answer of the link call, or of the claim check.</summary>
    public IGenericResult? Answer { get; set; }

    /// <summary>The target id a scenario names, the same for the same name.</summary>
    public Guid IdOf(string name)
    {
        if (!_ids.TryGetValue(name, out var id))
        {
            id = Guid.CreateVersion7();
            _ids[name] = id;
        }

        return id;
    }

    /// <summary>The store of the organization, over a connection that answers as the scenario says.</summary>
    public ConnectionDocumentRecordStore Store()
    {
        var connection = new Mock<IDocumentRecordConnection>();
        connection.Setup(c => c.Execute(It.IsAny<IDocumentRecordCommand<long>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<long>.Success(8));
        connection.Setup(c => c.Execute(It.IsAny<IDocumentRecordCommand<IReadOnlyList<ILinkKindDefinition>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<ILinkKindDefinition>>.Success([new LinkKind("Replaces")]));
        connection.Setup(c => c.Execute(It.IsAny<IDocumentRecordCommand<IReadOnlyList<string>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IReadOnlyList<string>>.Success([.. ConnectionKinds]));
        connection.Setup(c => c.Execute(It.IsAny<IDocumentRecordCommand<bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<bool>.Success(ConnectionFinds));

        return new ConnectionDocumentRecordStore(
            connection.Object, Organization, Tenant, [new CitedLinkTargetSource(Cited), .. OtherSources], NullLogger<ConnectionDocumentRecordStore>.Instance);
    }

    /// <summary>A link of the organization from a document to a target.</summary>
    public IDocumentLink Link(string targetKind, string targetName) => new DocumentLink(Guid.CreateVersion7(), targetKind, IdOf(targetName));

    private sealed record DocumentLink(Guid Id, string TargetKind, Guid TargetId) : IDocumentLink
    {
        public Guid OrganizationId => Organization;
        public string LinkKind => "Replaces";
        public Guid DocumentId { get; } = Guid.CreateVersion7();
    }

    private sealed record LinkKind(string Code) : ILinkKindDefinition
    {
        public Guid Id { get; } = Guid.CreateVersion7();
        public Guid? TenantId => null;
        public Guid? OrganizationId => null;
        public bool Locked => false;
        public string Name => Code;
    }
}
