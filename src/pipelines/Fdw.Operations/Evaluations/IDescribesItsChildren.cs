using System;
using System.Collections.Generic;
using Fdw.Operations.Configuration;
using Fdw.Services.Descriptions;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// What an evaluation type states when its configuration holds children that carry descriptions of their own (FDW-9497): the description type of those children,
/// their texts as a save carries them, and where a read puts each text back.
/// </summary>
/// <remarks>
/// <para>
/// An evaluation's own text is kept under the description type <c>Evaluation</c>. A type whose children are described too (a QualityInReferenceSet evaluation's
/// allowed values) states this capability, and <see cref="EvaluationConfigurationProvider"/> writes the children's texts as owned by the evaluation in the unit of its
/// save, fills them on every read that composes the evaluation, removes them with it, and lets a list search find the evaluation by them. A type that states nothing has
/// no described children.
/// </para>
/// <para>
/// The provider asks <c>EvaluationTypes.ByName(implementation) is IDescribesItsChildren</c> and never names a type.
/// </para>
/// </remarks>
public interface IDescribesItsChildren
{
    /// <summary>Gets the name of the owned <c>DescriptionTypes</c> option the children's texts are kept under.</summary>
    string ChildDescriptionType { get; }

    /// <summary>The texts of an evaluation's children, one for each child it holds, as the save carries them.</summary>
    /// <param name="configuration">An evaluation of this type.</param>
    /// <returns>Each child with its text, or with none; none at all when it holds no child.</returns>
    IReadOnlyList<OwnedDescription> ChildTexts(IEvaluationImplementationConfiguration configuration);

    /// <summary>Puts the texts read for an evaluation's children back on them.</summary>
    /// <param name="configuration">An evaluation of this type, as read.</param>
    /// <param name="texts">The text of each child that has one, by the child's Id.</param>
    void FillChildTexts(IEvaluationImplementationConfiguration configuration, IReadOnlyDictionary<Guid, string> texts);

    /// <summary>
    /// Carries onto an evaluation built again from its settings the Id and text of each child the stored evaluation holds that it holds again, so a change that keeps a
    /// child keeps its description; a child it no longer holds loses its text with the save.
    /// </summary>
    /// <param name="configured">The evaluation as built again, about to be saved.</param>
    /// <param name="stored">The evaluation as read, with its children's texts filled.</param>
    void KeepChildren(IEvaluationImplementationConfiguration configured, IEvaluationImplementationConfiguration stored);
}
