using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections.MsSql.ErrorHandlers;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.Sql.Tests;

/// <summary>
/// A SQL error answers with the status of its own kind. Before FDW-1180 every error without a handler fell to the
/// unhandled sentinel, whose number sits in the Dependency category: a NOT NULL violation from the application's own
/// insert reached the caller as a retryable 502 "downstream service unavailable", and the edge replaced that body.
/// </summary>
public sealed class SqlErrorHandlerStatusTests
{
    private static int StatusOf(int sqlErrorNumber)
    {
        var handler = SqlErrorHandlers.ByErrorNumber(sqlErrorNumber);
        var message = handler.CreateFailureMessage(NullLogger.Instance, new InvalidOperationException("the server's words"), "INSERT INTO t");
        return ResultCategories.ById(NumberOf(message) / 10000).HttpStatus;
    }

    private static int NumberOf(IGenericMessage message)
    {
        var code = message.Code.ShouldNotBeNull();
        return int.Parse(code[(code.AsSpan().LastIndexOf('-') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture);
    }

    [Theory]
    [InlineData(2601, 409)]
    [InlineData(2627, 409)]
    [InlineData(547, 409)]
    [InlineData(33504, 403)]
    [InlineData(51956, 409)] // FDW-4956: a staged key set the stage does not hold whole is refused, nothing flagged
    [InlineData(515, 500)]
    [InlineData(8003, 500)]
    [InlineData(18456, 502)] // FDW-4843: the platform's own login failing is a downstream fault, never the caller's 401
    [InlineData(229, 500)] // FDW-8525: the platform's own login lacking a grant is a configuration fault, never the caller's 401
    [InlineData(-2, 504)] // FDW-10131: the statement ran past its time limit
    [InlineData(1222, 503)] // FDW-10131: another session held the rows; the same statement can succeed later
    public void A_constraint_or_statement_error_answers_with_its_own_status(int sqlErrorNumber, int expectedStatus)
        => StatusOf(sqlErrorNumber).ShouldBe(expectedStatus);

    [Fact]
    public void ADeadlockVictimIsKnownByItsCodeAlsoAfterACallerAddsItsMessage()
    {
        var logged = new GenericMessage(MessageSeverity.Error, "SQL deadlock on 'INSERT INTO t'", "MSSQL-81000");

        var failed = SqlErrorHandlers.Failed(1205, 13, [logged]);

        failed.Messages.ShouldHaveSingleItem().ShouldBeSameAs(logged);
        FailureCategory.IsDeadlockVictim(failed).ShouldBeTrue();
        FailureCategory.IsDeadlockVictim(failed.Caused(new GenericMessage("the caller's message"))).ShouldBeTrue();
        FailureCategory.IsDeadlockVictim(((Result)failed).PassUp<int>()).ShouldBeTrue();
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(2627)]
    [InlineData(99999)]
    public void AnotherSqlErrorIsNoDeadlockVictim(int sqlErrorNumber)
        => FailureCategory.IsDeadlockVictim(SqlErrorHandlers.Failed(sqlErrorNumber, 16, [new GenericMessage("refused")])).ShouldBeFalse();

    [Fact]
    public void A_duplicate_key_is_the_catalogs_already_exists_number()
    {
        var message = SqlErrorHandlers.ByErrorNumber(2627)
            .CreateFailureMessage(NullLogger.Instance, new InvalidOperationException("x"), "INSERT INTO t");

        NumberOf(message).ShouldBe(40001);
    }

    [Fact]
    public void An_error_nobody_wrote_a_handler_for_still_answers_as_the_dependency_failure()
        => StatusOf(99999).ShouldBe(502);

    [Theory]
    [InlineData(2601)]
    [InlineData(2627)]
    [InlineData(547)]
    [InlineData(515)]
    [InlineData(8003)]
    [InlineData(33504)]
    [InlineData(51956)]
    public void Sending_the_same_statement_again_fails_the_same_way(int sqlErrorNumber)
        => SqlErrorHandlers.ByErrorNumber(sqlErrorNumber).IsRetryable.ShouldBeFalse();

    [Fact]
    public void The_server_message_is_carried_for_a_statement_the_application_built_wrongly()
    {
        var message = SqlErrorHandlers.ByErrorNumber(515)
            .CreateFailureMessage(NullLogger.Instance, new InvalidOperationException("Cannot insert NULL into 'IsEnabled'"), "INSERT INTO t");

        message.Message.ShouldContain("IsEnabled");
        message.Message.ShouldContain("515");
    }

    // Why (FDW-10588): SQL Server raises 547 for a foreign key and for a CHECK. A row a CHECK refuses was reported as a foreign key conflict, 409 "Refresh and try again".
    // The texts are the server's own, in English, German, Dutch, Japanese, Hungarian and Norwegian; the last two put the constraint's name before its kind.
    [Theory]
    [InlineData("The INSERT statement conflicted with the CHECK constraint \"CK_Line_Amount\". The conflict occurred in database \"Shop\", table \"dbo.Line\", column 'Amount'.")]
    [InlineData("Die INSERT-Anweisung steht in Konflikt mit der CHECK-Einschr\u00e4nkung \"CK_Line_Amount\". Der Konflikt trat in der Shop-Datenbank, Tabelle \"dbo.Line\", column 'Amount' auf.")]
    [InlineData("De instructie UPDATE is strijdig met de CHECK-beperking CK_Line_Amount. Het conflict is opgetreden in database Shop, tabel dbo.Line, column 'Amount'.")]
    [InlineData("INSERT \u30b9\u30c6\u30fc\u30c8\u30e1\u30f3\u30c8\u306f CHECK \u5236\u7d04 \"CK_Line_Amount\" \u3068\u7af6\u5408\u3057\u3066\u3044\u307e\u3059\u3002")]
    [InlineData("A(z) INSERT utas\u00edt\u00e1s \u00fctk\u00f6z\u00e9st eredm\u00e9nyezett a(z) \u201eCK_Line_Amount\u201d CHECK megk\u00f6t\u00e9ssel.")]
    [InlineData("Setningen INSERT er i konflikt med begrensningen CK_Line_Amount i CHECK. Konflikten oppstod i databasen Shop, tabell dbo.Line, column 'Amount'.")]
    [InlineData("The INSERT statement conflicted with the CHECK constraint \"CK_Line_Amount\". The conflict occurred in database \"Shop\", table \"dbo.FOREIGN KEY REFERENCE\".")]
    public void A_row_a_check_constraint_refuses_is_not_a_conflict_and_its_message_has_the_constraint(string serverText)
    {
        var message = SqlErrorHandlers.ByErrorNumber(547)
            .CreateFailureMessage(NullLogger.Instance, new InvalidOperationException(serverText), "INSERT INTO t");

        NumberOf(message).ShouldBe(90004);
        ResultCategories.ById(NumberOf(message) / 10000).HttpStatus.ShouldBe(500);
        message.Message.ShouldContain("CK_Line_Amount");
        message.Message.ShouldNotContain("foreign key constraint violated");
    }

    [Theory]
    [InlineData("The INSERT statement conflicted with the FOREIGN KEY constraint \"FK_Line_Order\". The conflict occurred in database \"Shop\", table \"dbo.Order\", column 'Id'.")]
    [InlineData("The INSERT statement conflicted with the FOREIGN KEY SAME TABLE constraint \"FK_Line_Parent\". The conflict occurred in database \"Shop\", table \"dbo.Line\", column 'Id'.")]
    [InlineData("The DELETE statement conflicted with the REFERENCE constraint \"FK_Line_Order\". The conflict occurred in database \"Shop\", table \"dbo.Line\", column 'OrderId'.")]
    [InlineData("The DELETE statement conflicted with the SAME TABLE REFERENCE constraint \"FK_Line_Parent\". The conflict occurred in database \"Shop\", table \"dbo.Line\", column 'ParentId'.")]
    [InlineData("Die DELETE-Anweisung steht in Konflikt mit der REFERENCE-Einschr\u00e4nkung \"FK_Line_Order\".")]
    [InlineData("A(z) INSERT utas\u00edt\u00e1s \u00fctk\u00f6z\u00e9st eredm\u00e9nyezett a(z) \u201eFK_Line_CHECK\u201d FOREIGN KEY megk\u00f6t\u00e9ssel.")]
    [InlineData("The INSERT statement conflicted with the FOREIGN KEY constraint \"FK of the CHECK\". The conflict occurred in database \"CHECK\", table \"dbo.CHECK\", column 'Id'.")]
    [InlineData("a text with none of the kinds")]
    public void A_foreign_key_violation_stays_a_conflict_whatever_its_names_hold(string serverText)
    {
        var message = SqlErrorHandlers.ByErrorNumber(547)
            .CreateFailureMessage(NullLogger.Instance, new InvalidOperationException(serverText), "INSERT INTO t");

        NumberOf(message).ShouldBe(40000);
        ResultCategories.ById(NumberOf(message) / 10000).HttpStatus.ShouldBe(409);
    }

    [Fact]
    public void No_two_handlers_claim_the_same_error_number()
    {
        // Why: ByErrorNumber keeps the first handler for a number and drops the rest without a word.
        var claimed = SqlErrorHandlers.All().SelectMany(handler => handler.SqlErrorNumbers).ToList();

        claimed.Count.ShouldBe(claimed.Distinct().Count());
    }

    [Theory]
    [InlineData(8134, 16)]
    [InlineData(102, 15)]
    [InlineData(245, 16)]
    [InlineData(50000, 16)]
    [InlineData(8115, 16)]
    public void A_statement_the_server_rejects_on_a_working_connection_is_a_validation_failure_that_is_not_retried(int sqlErrorNumber, int sqlErrorClass)
    {
        // Why (FDW-4361): a divide by zero in a script had no handler and fell to the unhandled sentinel, a retryable Dependency failure, so a run that stopped
        // on it was read as an unreachable connection and never counted toward a failure threshold.
        var handler = SqlErrorHandlers.ByError(sqlErrorNumber, sqlErrorClass);
        var message = handler.CreateFailureMessage(NullLogger.Instance, new InvalidOperationException("Divide by zero error encountered."), "SELECT 1/0");

        NumberOf(message).ShouldBe(22007);
        ResultCategories.ById(NumberOf(message) / 10000).HttpStatus.ShouldBe(400);
        handler.IsRetryable.ShouldBeFalse();
        message.Message.ShouldContain("Divide by zero");
    }

    [Theory]
    [InlineData(208, 16, 30000)]
    [InlineData(229, 14, 69001)] // FDW-8525: the platform's own login lacking a grant is a configuration fault, never the caller's 401
    [InlineData(2627, 14, 40001)]
    [InlineData(547, 16, 40000)]
    [InlineData(18456, 14, 71037)]
    [InlineData(4060, 11, 71022)]
    [InlineData(1205, 13, 81000)]
    [InlineData(1222, 16, 81002)]
    [InlineData(-2, 11, 111001)]
    public void A_number_with_its_own_handler_keeps_it_whatever_its_class(int sqlErrorNumber, int sqlErrorClass, int expectedCode)
    {
        var message = SqlErrorHandlers.ByError(sqlErrorNumber, sqlErrorClass)
            .CreateFailureMessage(NullLogger.Instance, new InvalidOperationException("x"), "SELECT 1");

        NumberOf(message).ShouldBe(expectedCode);
    }

    [Theory]
    [InlineData(1222, 16)]
    [InlineData(-2, 11)]
    public void A_lock_or_query_timeout_is_still_retried_and_is_not_taken_for_a_statements_own_error(int sqlErrorNumber, int sqlErrorClass)
        => SqlErrorHandlers.ByError(sqlErrorNumber, sqlErrorClass).IsRetryable.ShouldBeTrue();

    [Theory]
    [InlineData(17)]
    [InlineData(19)]
    [InlineData(20)]
    [InlineData(25)]
    [InlineData(10)]
    public void A_class_no_handler_claims_still_answers_as_the_unhandled_dependency_failure(int sqlErrorClass)
    {
        var handler = SqlErrorHandlers.ByError(99999, sqlErrorClass);
        var message = handler.CreateFailureMessage(NullLogger.Instance, new InvalidOperationException("x"), "SELECT 1");

        NumberOf(message).ShouldBe(71017);
        ResultCategories.ById(NumberOf(message) / 10000).HttpStatus.ShouldBe(502);
    }

    [Fact]
    public void A_sign_in_the_driver_could_not_make_is_a_server_fault_and_not_a_statement_the_server_refused()
    {
        // Why (FDW-8826): "Cannot generate SSPI context" is raised by the driver with number 0 and class 11, and the class fallback read it as a statement the server
        // refused: MSSQL-22007, a 400 that told the caller to check its input, for a sign-in of the host's own that failed.
        var handler = SqlErrorHandlers.ByError(0, 11);
        var message = handler.CreateFailureMessage(
            NullLogger.Instance, new InvalidOperationException("The target principal name is incorrect.  Cannot generate SSPI context."), "SELECT 1");

        NumberOf(message).ShouldBe(71052);
        ResultCategories.ById(NumberOf(message) / 10000).HttpStatus.ShouldBe(502);
        handler.IsRetryable.ShouldBeTrue();
    }

    [Fact]
    public void The_driver_failure_says_nothing_of_what_the_connection_was_given()
    {
        var message = SqlErrorHandlers.ByError(0, 11).CreateFailureMessage(
            NullLogger.Instance, new InvalidOperationException("Server=db;User Id=sa;Password=hunter2"), "CONNECT db/Ops");

        message.Message.ShouldNotContain("hunter2");
        message.Message.ShouldNotContain("User Id");
        message.Message.ShouldContain("CONNECT db/Ops");
    }

    [Theory]
    [InlineData(-1000, 11)]
    [InlineData(-2146893019, 16)]
    public void A_driver_error_no_handler_claims_is_not_read_by_its_class_as_a_refused_statement(int sqlErrorNumber, int sqlErrorClass)
    {
        var message = SqlErrorHandlers.ByError(sqlErrorNumber, sqlErrorClass)
            .CreateFailureMessage(NullLogger.Instance, new InvalidOperationException("x"), "SELECT 1");

        NumberOf(message).ShouldBe(71017);
    }

    [Fact]
    public void No_two_handlers_claim_the_same_severity_class()
    {
        var claimed = SqlErrorHandlers.All().SelectMany(handler => handler.SqlErrorClasses).ToList();

        claimed.Count.ShouldBe(claimed.Distinct().Count());
    }

    [Fact]
    public void A_write_refused_by_row_level_security_is_forbidden_and_does_not_carry_the_server_text()
    {
        var message = SqlErrorHandlers.ByErrorNumber(33504)
            .CreateFailureMessage(NullLogger.Instance, new InvalidOperationException("The attempted operation failed because the target object 'devConfigurationDb.conn.ConnectionDisabled' has a block predicate"), "INSERT INTO t");

        FailureCategory.IsForbidden(Failure.From(message)).ShouldBeTrue();
        message.Message.ShouldNotContain("devConfigurationDb");
        message.Message.ShouldNotContain("block predicate");
    }
}
