using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Documents.Records.Abstractions;
using Fdw.Documents.Records.Abstractions.Definitions;
using Fdw.Documents.Records.Abstractions.Results;
using Fdw.Results;

namespace Fdw.Documents.Records.Endpoints;

/// <summary>The kinds of document definition, by the names <see cref="DefinitionKinds"/> holds. A name that is none of them finds <c>NotFound</c>.</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(DocumentDefinitionKindBase), typeof(IDocumentDefinitionKind), typeof(DocumentDefinitionKinds))]
public abstract partial class DocumentDefinitionKinds : TypeCollectionBase<DocumentDefinitionKindBase, IDocumentDefinitionKind>
{
}
