using Fdw.Messages;

namespace Fdw.Results.Tests;

/// <summary>
/// A test option for one code, standing for the option a domain adds. Registered by <see cref="ProbeRegistration"/> before any test
/// reads the collection, the way an entry point's module initializer registers the options of the packages it references.
/// </summary>
[ResultCodeOption(ProbeCode)]
public sealed class ProbeResultType : ResultTypeBase
{
    /// <summary>The code the option handles; band 9, a code no real option uses.</summary>
    public const int ProbeCode = 99999;

    /// <summary>The code of the message the option's failure carries.</summary>
    public const string MarkerCode = "TEST-99999";

    public ProbeResultType()
        : base(ProbeCode, "Probe")
    {
    }

    // The probe answers as its band (9, Internal) does: a domain's own option states its answer, and these are the ones the band states.
    /// <inheritdoc/>
    public override int HttpStatus => ResultCategories.ById(9).HttpStatus;

    /// <inheritdoc/>
    public override string ClientMessage => ResultCategories.ById(9).ClientMessage;

    /// <inheritdoc/>
    public override string? ClientAction => ResultCategories.ById(9).ClientAction;

    /// <inheritdoc/>
    public override bool IsRetryable => ResultCategories.ById(9).IsRetryable;

    /// <inheritdoc/>
    public override Result<T> Process<T>(Result received, ResultContext context) =>
        Failure.From(GenericMessage.Create(MessageSeverity.Error, "handled by the probe", MarkerCode, "Test", ProbeCode));
}
