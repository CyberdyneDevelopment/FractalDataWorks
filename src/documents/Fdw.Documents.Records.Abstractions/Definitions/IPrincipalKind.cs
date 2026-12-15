using Fdw.Collections;

namespace Fdw.Documents.Records.Abstractions.Definitions;

/// <summary>A kind of principal a definition names (FDW-9034).</summary>
public interface IPrincipalKind : ITypeOption<int, PrincipalKindBase>
{
}
