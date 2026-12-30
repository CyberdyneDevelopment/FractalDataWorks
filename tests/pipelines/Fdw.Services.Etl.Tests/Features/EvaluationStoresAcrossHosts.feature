@FDW-9499 @FDW-9548 @P0 @Etl
Feature: The entries and judgments of evaluations are kept in the operational store every host shares
  A rule that fires on entry fires once while its criteria hold, on whichever host judges the subject: the open entry is a row of ops.EvaluationEntry, not
  a set in one host's memory, so a second host, a restart or a slot swap does not fire it again. Each evaluation's judgment of a subject is kept as one row
  of ops.EvaluationJudgment, read only by a caller who reaches the tenant it belongs to. The runner, the PipelineRun type's factory and both stores are the
  real ones; the hosts share one store, as two copies of a host share OpsDb.

  Background:
    Given the pipeline "Orders" whose evaluation "Failing" fires on entry when 2 runs in a row failed
    And two hosts that keep their evaluations in the same operational store

  Scenario: A rule that fires on entry fires once, and a second host that judges the same failures does not fire it again
    Given the pipeline's runs, newest first, are "Failed, Failed"
    When host 1 judges the pipeline's run
    And host 2 judges the pipeline's run
    Then the policy acted 1 time
    And host 2 wrote the line "EntryAlreadyOpen"
    And the store holds 1 open and 0 left entries of "Failing"

  Scenario: An entry is left when the criteria stop holding, and the next failures fire the rule again on the other host
    Given the pipeline's runs, newest first, are "Failed, Failed"
    And host 1 judges the pipeline's run
    And the pipeline's runs, newest first, are "Succeeded, Failed, Failed"
    And host 2 judges the pipeline's run
    And the pipeline's runs, newest first, are "Failed, Failed, Succeeded"
    When host 2 judges the pipeline's run
    Then the policy acted 2 times
    And the store holds 1 open and 1 left entries of "Failing"

  Scenario: A host that loses the race to open the entry finds it open and does not fire
    Given the pipeline's runs, newest first, are "Failed, Failed"
    And host 1 judges the pipeline's run
    And host 2's next read of the entries is answered as the store stood before host 1's insert
    When host 2 judges the pipeline's run
    Then the policy acted 1 time
    And host 2 wrote the line "EntryAlreadyOpen"
    And the store holds 1 open and 0 left entries of "Failing"

  Scenario: An entry the store refuses to keep fires nothing, and the judgment fails with the reason
    Given the pipeline's runs, newest first, are "Failed, Failed"
    And the store refuses every entry
    When host 1 judges the pipeline's run
    Then host 1's judgment failed with the line "EntryNotKept"
    And the policy acted 0 times

  Scenario: One judgment row is kept per evaluation and subject, and a judgment that does not fire keeps the last fire
    Given the pipeline's runs, newest first, are "Failed, Failed"
    And host 1 judges the pipeline's run
    And the pipeline's runs, newest first, are "Succeeded, Failed, Failed"
    When host 2 judges the pipeline's run
    Then the store holds 1 judgment of "Failing" on the pipeline
    And its judgment reads "NotFired" at host 2's judgment, last fired by the policy "turn-it-off" at host 1's judgment

  Scenario Outline: The last judgments of a subject are read only for the tenants the caller reaches
    Given the pipeline's runs, newest first, are "Failed, Failed"
    And host 1 judges the pipeline's run
    When a caller who reaches "<reach>" reads the last judgments of the pipeline
    Then the caller reads <count> last judgments of "Failing"

    Examples:
      | reach                    | count |
      | the pipeline's tenant    | 1     |
      | every tenant             | 1     |
      | another tenant only      | 0     |
      | every tenant but its own | 0     |

  Scenario: A host that states no operational store keeps nothing and fires nothing
    Given a third host that states no operational store
    And the pipeline's runs, newest first, are "Failed, Failed"
    When host 3 judges the pipeline's run
    Then host 3's judgment failed with the line "EvaluationStoreNotStated"
    And the policy acted 0 times
