@FDW-9867 @P0 @Quality
Feature: A run of a data set's evaluations keeps each verdict and fires the policies of their rules
  A run of a data set's evaluations reads the data set, checks each one, keeps each verdict as a row of dq.QualityRuleExecution under the evaluation's id
  and type (FDW-1363, FDW-9497), and then judges the rules the evaluation states, so a policy fires when a check finds what a rule states. A verdict that cannot be kept is the answer, never an unrecorded pass, and nothing fires after it.

  Background:
    Given the stored data set "Teams"
    And the host keeps the executions in the store "OpsDb"

  Scenario: A failed check is kept with its counts under the evaluation and its type
    Given the "QualityNotNull" evaluation "Teams have a name" on "Teams" with the settings "FieldName=Name"
    When the evaluations of "Teams" check the names "Patriots, (null), Jets"
    Then the check of "Teams have a name" answered "Failed" with 1 failure of 3 rows
    And one execution was written to the store "OpsDb", path "dq", container "QualityRuleExecution"
    And the execution states the evaluation "Teams have a name", the type "QualityNotNull", the severity "Warning", the data set "Teams" and the field "Name"
    And the execution states the outcome "Failed" with 2 passed, 1 failed and 0 skipped, and no error

  Scenario: A check that could not judge the rows is kept as not judged, with its reason, and never as a pass
    Given the "QualityCustomExpression" evaluation "Teams score" on "Teams" with the settings "Expression=Points > 0"
    When the evaluations of "Teams" check the names "Patriots, Jets, Bills"
    Then the check of "Teams score" answered "NotJudged" with 0 failures of 3 rows
    And the execution states the outcome "NotJudged" with 0 passed, 0 failed and 3 skipped, and the error "ExpressionNotSupported: no evaluator reads a CustomExpression yet"

  Scenario: An evaluation's rule fires its policy when the check finds what it states
    Given the "QualityNotNull" evaluation "Teams have a name" on "Teams" with the settings "FieldName=Name"
    And the Notify policy "Tell the data team"
    And the rule "Teams have a name" fires "Tell the data team" when "violations" is at least 1
    When the evaluations of "Teams" check the names "Patriots, (null), Jets"
    Then the policy "Tell the data team" acted once, on the read of "Teams"

  Scenario: An evaluation's rule fires nothing when the check does not find what it states
    Given the "QualityNotNull" evaluation "Teams have a name" on "Teams" with the settings "FieldName=Name"
    And the Notify policy "Tell the data team"
    And the rule "Teams have a name" fires "Tell the data team" when "violations" is at least 1
    When the evaluations of "Teams" check the names "Patriots, Jets"
    Then no policy acted

  Scenario: A host that states no store for the executions is refused, and nothing is written or fired
    Given the "QualityNotNull" evaluation "Teams have a name" on "Teams" with the settings "FieldName=Name"
    And the Notify policy "Tell the data team"
    And the rule "Teams have a name" fires "Tell the data team" when "violations" is at least 1
    And the host states no store for the executions
    When the evaluations of "Teams" check the names "Patriots, (null), Jets"
    Then the check is refused with the code "QUALITYENDPOINTS-60003"
    And no execution was written
    And no policy acted

  Scenario: A verdict the store refuses to keep is the answer, and nothing fires
    Given the "QualityNotNull" evaluation "Teams have a name" on "Teams" with the settings "FieldName=Name"
    And the Notify policy "Tell the data team"
    And the rule "Teams have a name" fires "Tell the data team" when "violations" is at least 1
    And the store refuses every write
    When the evaluations of "Teams" check the names "Patriots, (null), Jets"
    Then the check is refused with the code "QUALITYENDPOINTS-20004"
    And no policy acted

  Scenario: A caller with no active tenant has nothing to keep a verdict under
    When the tenant of a caller with no active tenant is read
    Then the check is refused with the code "QUALITYENDPOINTS-20002"

  Scenario: A read of the data set the gateway refuses is that failure, and answers 400 with the reason
    Given the gateway refuses the read of "Secrets" because the store "PlatformConfiguration" is the host's own
    When the rows of "Secrets" are read for a check
    Then the read fails and answers 400 with a reason that states "PlatformConfiguration"
    And the gateway was asked once for the data set "Secrets"

  Scenario: A read of the data set that ran carries its rows
    Given the gateway reads the names "Patriots, Jets" from "NflTeams"
    When the rows of "NflTeams" are read for a check
    Then the read carries 2 rows
