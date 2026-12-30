using System;

namespace Fdw.Services.Workspaces;

/// <summary>The thing a workspace document is about (FDW-8981): a data set, data store, container, path or pipeline, by its kind and its durable id.</summary>
/// <param name="Kind">The subject's kind, one of the <c>DocumentLinkTargetKinds</c> options (FDW-8979).</param>
/// <param name="Id">The subject's durable id.</param>
public sealed record WorkspaceDocumentSubject(string Kind, Guid Id);
