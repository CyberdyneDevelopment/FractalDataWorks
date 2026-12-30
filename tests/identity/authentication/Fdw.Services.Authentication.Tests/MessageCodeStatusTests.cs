using System;
using System.Globalization;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Results;
using System.Linq;
using Fdw.Services.Authentication.Abstractions.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Fdw.Services.Authentication.Execution;
using Fdw.Services.Authentication.Flow;
using Fdw.Services.Authentication.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Authentication.Tests;

/// <summary>
/// FDW-4843: a code's category is its number divided by 10000, and the category chooses the HTTP status. The sign-in refusals sat
/// in Internal (500) and the host's own authentication settings in Dependency (502, retried). A refusal is now the caller's 4xx and a
/// settings fault the host's 500. The redemption and resume refusals are each one refusal on purpose (missing, expired and used
/// read the same, or the answer would say the code was real), so each keeps one code and one status.
/// </summary>
public sealed class MessageCodeStatusTests
{
    private static int StatusOf(IGenericMessage message)
    {
        var code = message.Code.ShouldNotBeNull();
        return ResultCategories.ById(int.Parse(code[(code.AsSpan().LastIndexOf('-') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture) / 10000).HttpStatus;
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void ASignInCodeThatRedeemsNothingAnswersUnauthorized()
        => StatusOf(DatabaseAuthorizationCodeStoreLog<DatabaseAuthorizationCodeStore>.NotRedeemable(NullLogger<DatabaseAuthorizationCodeStore>.Instance)).ShouldBe(401);

    [Fact]
    [Trait("Priority", "P1")]
    public void AResumeTokenThatResumesNothingAnswersUnauthorizedFromEitherStore()
    {
        StatusOf(DatabaseExecutionStoreLog<DatabaseExecutionStore>.NotResumable(NullLogger<DatabaseExecutionStore>.Instance)).ShouldBe(401);
        StatusOf(ExecutionStoreLog<InMemoryExecutionStore>.NotResumable(NullLogger<InMemoryExecutionStore>.Instance)).ShouldBe(401);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void AFlowNobodyConfiguredAnswersNotFound()
        => StatusOf(FlowProviderLog<AuthenticationFlowProvider>.NoSuchFlow(NullLogger<AuthenticationFlowProvider>.Instance, "ghost", "password")).ShouldBe(404);

    [Fact]
    [Trait("Priority", "P1")]
    public void AnAuthenticationEntryWithoutANameAnswersServerError()
        => StatusOf(AuthenticationValidationLog<MessageCodeStatusTests>.EntryMissingName(NullLogger<MessageCodeStatusTests>.Instance, "AuthenticationServices:0")).ShouldBe(500);

    // FDW-8575: a sign-in that checked a credential and refused it, and one that had nothing to check, are the caller's 401 and 400, with the
    // same text whatever the cause so the answer says nothing the caller could use.
    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    [InlineData("CredentialRefused", 401, "The credential was not accepted")]
    [InlineData("CredentialNotPresented", 400, "A credential is required to sign in")]
    public void ACredentialCodeAnswersItsStatusAndOneText(string name, int status, string text)
    {
        var code = AuthenticationResultCodes.ByName(name);

        ResultCategories.ById(code.Id / 10000).HttpStatus.ShouldBe(status);
        code.FormatClientMessage().ShouldBe(text);
        code.FormatClientMessage(ResultDetails.Create("username", "dana")).ShouldBe(text);
    }

    // The answer a caller reads for a refused credential is the same whatever the step knew: a wrong password and an unknown user are two
    // messages for the operator and one problem for the caller, with the cause only in the log.
    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    [InlineData("Refused the credential presented for 'dana'")]
    [InlineData("Refused the credential presented for 'nobody-by-that-name'")]
    [InlineData("A token claiming issuer 'https://idp.test' was rejected: SecurityTokenInvalidSignatureException")]
    public void ARefusedCredentialAnswers401WithOneTextAndNoCause(string cause)
    {
        var refusal = CredentialRefusals.Refused(new GenericMessage(MessageSeverity.Information, cause, "AUTHENTICATION-51273"));

        var (status, problem) = ResultHttpStatusMapper.Map(refusal, new DefaultHttpContext());

        status.ShouldBe(401);
        problem.Extensions["code"].ShouldBe("AUTHENTICATION-50003");
        var detail = problem.Detail.ShouldNotBeNull();
        detail.ShouldBe("The credential was not accepted");
        detail.ShouldNotContain("dana");
        detail.ShouldNotContain("idp.test");
        refusal.RootCause.HasValue.ShouldBeTrue();
        refusal.RootCause.GetValueOrDefault().Messages.Select(message => message.Message).ShouldContain(cause);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void ANotPresentedCredentialAnswers400()
    {
        var refusal = CredentialRefusals.NotPresented(new GenericMessage(MessageSeverity.Information, "A username and password are required", "AUTHENTICATION-21309"));

        var (status, problem) = ResultHttpStatusMapper.Map(refusal, new DefaultHttpContext());

        status.ShouldBe(400);
        problem.Extensions["code"].ShouldBe("AUTHENTICATION-20002");
        problem.Detail.ShouldBe("A credential is required to sign in");
    }

    [Fact]
    [Trait("Priority", "P1")]
    public void ARejectedTokenIsAnAuthenticationFailure()
        => StatusOf(AuthenticationValidationLog<MessageCodeStatusTests>.TokenRejected(NullLogger<MessageCodeStatusTests>.Instance, "Local", "expired")).ShouldBe(401);

    // FDW-9079 (Release-Supervisor 2026-12-05): "ONE line per refused sign-in, no exception". The step's MessageLogging method writes the
    // line and returns the message; Refused and NotPresented carry the code on the chain and write nothing beside it.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void ARefusedCredentialWritesExactlyOneLogLine()
    {
        var lines = new LineCounter();

        var refusal = CredentialRefusals.Refused(AuthenticationValidationLog<MessageCodeStatusTests>.TokenRejected(lines.ForOwner<MessageCodeStatusTests>(), "Local", "expired"));

        lines.Lines.ShouldBe(1);
        refusal.Code.ShouldBe(AuthenticationResultCodes.ByName("CredentialRefused"));
        refusal.RootCause.HasValue.ShouldBeTrue();
        refusal.RootCause.GetValueOrDefault().Messages.ShouldHaveSingleItem();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public void ANotPresentedCredentialWritesExactlyOneLogLine()
    {
        var lines = new LineCounter();

        var refusal = CredentialRefusals.NotPresented(AuthenticationValidationLog<MessageCodeStatusTests>.TokenRejected(lines.ForOwner<MessageCodeStatusTests>(), "Local", "missing"));

        lines.Lines.ShouldBe(1);
        refusal.Code.ShouldBe(AuthenticationResultCodes.ByName("CredentialNotPresented"));
    }

    private sealed class LineCounter : ILogger
    {
        public int Lines { get; private set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines++;
    }
}
