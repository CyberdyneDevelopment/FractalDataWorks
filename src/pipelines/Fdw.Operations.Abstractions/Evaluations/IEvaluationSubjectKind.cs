using Fdw.Collections;
using Fdw.Services.Abstractions;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>A kind of subject an evaluation can be attached to (FDW-3936): where its link table lives.</summary>
public interface IEvaluationSubjectKind : ITypeOption<int, IEvaluationSubjectKind>
{
    /// <summary>Gets the path (schema) of the kind's evaluation link table.</summary>
    string PathName { get; }

    /// <summary>Gets the name of the kind's evaluation link table.</summary>
    string ContainerName { get; }

    /// <summary>Gets what a link's subject id cites: the domain a link to this option asks whether the subject exists in, or why nothing is asked (FDW-6221).</summary>
    Citation Cites { get; }

    /// <summary>Gets whether attaching to or detaching from a subject of this kind takes a right over the subject (FDW-11040).</summary>
    bool ChangeTakesARight { get; }
}
