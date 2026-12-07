namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>What a workspace type states about promotions: whether it holds work in development, and whether it accepts finished things promoted into it (FDW-9443).</summary>
/// <remarks>
/// A workspace is of one type, named by the implementation of its domain row. Each type states both properties, nothing is defaulted, and a promotion
/// decides by them: no code compares a type's name. This is the shape the type collection values route reads off a workspace type, so a console can
/// offer a target without knowing which types exist.
/// </remarks>
public interface IWorkspacePromotionShape
{
    /// <summary>Gets whether a workspace of this type holds work in development: things a team sketches before they are finished.</summary>
    bool HoldsDevelopmentWork { get; }

    /// <summary>Gets whether a workspace of this type accepts finished things promoted into it from a workspace of another type.</summary>
    bool AcceptsPromotions { get; }

    /// <summary>Gets whether work held in a workspace of this type may be promoted into a workspace of <paramref name="target"/>.</summary>
    /// <param name="target">The type of the workspace promoted into.</param>
    /// <returns><see langword="true"/> when this type holds development work and the target accepts promotions: one rule, stated by the two properties.</returns>
    bool MayPromoteInto(IWorkspacePromotionShape target);
}
