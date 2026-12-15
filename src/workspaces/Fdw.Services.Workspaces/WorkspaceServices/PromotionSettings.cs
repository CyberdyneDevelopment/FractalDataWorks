namespace Fdw.Services.Workspaces;

/// <summary>
/// What a promotion out of a workspace asks of the items it moves (FDW-8984).
/// </summary>
/// <remarks>
/// Configuration, never code: the default is the workspace service type option's declared default (<c>PromotionRequiresQuestionsAnswered</c>), a host
/// changes it at registration with <c>ServiceTypeDefaults.Override</c>, and a value stated under <c>Workspaces:Default</c> wins. The registration builds
/// one of these from what applies.
/// </remarks>
public sealed class PromotionSettings
{
    /// <summary>The key a host states the setting under, and the key of the option's declared default.</summary>
    public const string RequiresQuestionsAnsweredKey = "PromotionRequiresQuestionsAnswered";

    /// <summary>Initializes a new instance of the <see cref="PromotionSettings"/> class.</summary>
    /// <param name="requiresQuestionsAnswered">Whether a promotion is refused while an item in it has a question about it that is not answered.</param>
    public PromotionSettings(bool requiresQuestionsAnswered)
    {
        RequiresQuestionsAnswered = requiresQuestionsAnswered;
    }

    /// <summary>Gets whether a promotion is refused while an item in it has a question about it that is not answered.</summary>
    public bool RequiresQuestionsAnswered { get; }
}
