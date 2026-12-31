using Fdw.Messages;
using Fdw.Services.LanguageModels.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.LanguageModels.Tests;

/// <summary>Acceptance criterion 9: each named failure is its own coded message.</summary>
public sealed class CodedFailureTests
{
    private static readonly ILogger<CodedFailureTests> Logger = NullLogger<CodedFailureTests>.Instance;

    private static IEnumerable<(string Name, string Code, IGenericMessage Message)> Failures()
    {
        yield return ("RateLimited", "LANGUAGEMODELS-80001", LanguageModelLog<CodedFailureTests>.RateLimited(Logger, "m"));
        yield return ("ContextTooLarge", "LANGUAGEMODELS-21000", LanguageModelLog<CodedFailureTests>.ContextTooLarge(Logger, "m"));
        yield return ("ContentFiltered", "LANGUAGEMODELS-21001", LanguageModelLog<CodedFailureTests>.ContentFiltered(Logger, "m"));
        yield return ("ProviderUnavailable", "LANGUAGEMODELS-70000", LanguageModelLog<CodedFailureTests>.ProviderUnavailable(Logger, "m", "status 503"));
        yield return ("ProviderRefused", "LANGUAGEMODELS-21002", LanguageModelLog<CodedFailureTests>.ProviderRefused(Logger, "m", "status 400"));
        yield return ("ModelNotConfigured", "LANGUAGEMODELS-60001", LanguageModelLog<CodedFailureTests>.ModelNotConfigured(Logger, "m"));
        yield return ("CapabilityNotCarried", "LANGUAGEMODELS-21003", LanguageModelLog<CodedFailureTests>.CapabilityNotCarried(Logger, "m", "Vision"));
        yield return ("EffortNotCarried", "LANGUAGEMODELS-21004", LanguageModelLog<CodedFailureTests>.EffortNotCarried(Logger, "m", "High"));
        yield return ("ModelIdMissing", "LANGUAGEMODELS-20000", LanguageModelLog<CodedFailureTests>.ModelIdMissing(Logger, "m"));
        yield return ("MaxOutputTokensInvalid", "LANGUAGEMODELS-21005", LanguageModelLog<CodedFailureTests>.MaxOutputTokensInvalid(Logger, "m"));
        yield return ("SecretNotFound", "LANGUAGEMODELS-30000", LanguageModelLog<CodedFailureTests>.SecretNotFound(Logger, "m", "Secrets", "KeyName"));
        yield return ("ProviderStopNotMapped", "LANGUAGEMODELS-90004", LanguageModelLog<CodedFailureTests>.ProviderStopNotMapped(Logger, "m", "pause_turn"));
    }

    [Fact]
    public void EveryNamedFailureCarriesItsOwnCode()
    {
        foreach (var (name, code, message) in Failures())
            message.Code.ShouldBe(code, name);
    }

    [Fact]
    public void NoTwoFailuresShareACode()
    {
        var codes = Failures().Select(f => f.Code).ToList();
        codes.Distinct(StringComparer.Ordinal).Count().ShouldBe(codes.Count);
    }

    [Fact]
    public void ASecretFailureStatesTheSecretsNameAndNeverAValue()
    {
        var message = LanguageModelLog<CodedFailureTests>.SecretNotFound(Logger, "m", "Secrets", "KeyName");

        message.Message.ShouldContain("KeyName");
        message.Message.ShouldContain("Secrets");
    }
}
