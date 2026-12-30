using Fdw.Collections;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>Base class for the kinds of credential (FDW-9787). The kind's name is <see cref="TypeOptionBase{TKey,T}.Name"/>.</summary>
public abstract class CredentialKindBase : TypeOptionBase<CredentialKindBase>, ICredentialKind
{
    /// <summary>Initializes a new instance of the <see cref="CredentialKindBase"/> class.</summary>
    /// <param name="name">The kind's name.</param>
    /// <param name="schemePrefix">The start of the authentication type of this kind's identities.</param>
    /// <param name="detailsRequired">Whether a credential of this kind must carry authorization details to reach a declared target.</param>
    protected CredentialKindBase(string name, string schemePrefix, bool detailsRequired) : base(name)
    {
        SchemePrefix = schemePrefix;
        DetailsRequired = detailsRequired;
    }

    /// <inheritdoc />
    public string SchemePrefix { get; }

    /// <inheritdoc />
    public bool DetailsRequired { get; }
}
