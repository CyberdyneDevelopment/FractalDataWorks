@FDW-9639 @Etl @P0
Feature: The records of a run are buffered and drained before the run reads them
  A run's records (its move to Running, its failure kind, its metrics row and its Complete), its failure report and an orchestration run's node records
  each go through a generated buffered writer of the run (BufferScopes.Run, FDW-9639). The move to Running is queued ahead of Complete in the same writer,
  so the records are written in the order the run made them; the run drains its writers before anything at its end reads what they wrote, and before it tells
  anyone it ended. The failure report reads the run, so it is queued only after the drain that wrote the run's Complete.

  Scenario: A run's move to Running, its failure kind and its end are written in order after the drain, and a reader in the run's scope sees them
    Given a run's records writer in the run's scope
    When the run records that it is running, that it failed, and that it ended failed
    And the run's scope drains its writers
    Then what the run wrote was, in order, "Triggered, Initialized, Running, run.failed, Complete"
    And a reader of the run in the same scope sees it ended "Failed"

  Scenario: What a run was given is written after the drain, ahead of its move to Running, and a reader in the run's scope sees it
    Given a run's records writer in the run's scope
    When a run given the parameter "Which" starts
    And the run's scope drains its writers
    Then what the run wrote was, in order, "parameters.given, Triggered, Initialized, Running"
    And a reader of the run in the same scope sees that it was given the parameter "Which"

  Scenario: The end of a run is written before anyone is told it ended, even when its metrics row cannot be written
    Given a run's records writer in the run's scope
    When the run ends failed with the code "Exception" and the message "it failed"
    Then what the run wrote was, in order, "Complete, broadcast, signal"
    And a reader of the run in the same scope sees it ended "Failed"

  Scenario: A run's failure report is judged after the run's Complete and the drain that wrote it
    Given a run's records writer in the run's scope
    When the run ends failed with the code "Exception" and the message "it failed"
    And the run's failure report is queued and the run's scope drains its writers
    Then what the run wrote was, in order, "Complete, broadcast, signal, report read"

  Scenario: An orchestration run's node records are written in order after the drain, and a reader in the run's scope sees them
    Given an orchestration run's node records writer in the run's scope
    When the orchestration records its root running, a child running, the child ended and the root ended
    And the run's scope drains its writers
    Then what the run wrote was, in order, "root:Running, child:Running, child:Complete, root:Complete"
    And a reader of the run in the same scope sees it ended "Succeeded"
