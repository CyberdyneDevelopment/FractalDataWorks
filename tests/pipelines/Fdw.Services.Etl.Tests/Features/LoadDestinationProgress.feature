@FDW-3785 @FDW-3840 @FDW-4957 @FDW-9639 @Etl
Feature: What a load destination tells the run's records while it loads
  A load destination of a tracked run reports what it has committed while it loads (FDW-3785): the target emptied, and the rows committed after
  each batch, so a run that is stopped or lost still says how far its load got. Each report carries the total so far, so only the latest matters,
  and a destination writes at most once every interval besides its first commit, a target emptied and its final figure (FDW-4957). An Insert load
  that does not empty its target does not repeat to the same result (FDW-3840). The destination here loads players into "Players" of the store
  "Exports" through a connection that records each command.

  @P0
  Scenario: Every committed batch is reported with the total so far
    Given the players
      | team    | name    |
      | Chiefs  | Mahomes |
      | Broncos | Nix     |
      | Chiefs  | Kelce   |
    When the players are inserted in a tracked run, reporting what was committed every 0 seconds
    Then the load succeeded
    And 2 commits were reported
    And every commit reported is of "dst", with the target not emptied and the set not whole
    And no commit reported repeats to the same result
    And the first commit reported holds fewer rows than the second
    And the last commit reported holds the rows the destination loaded

  @P0
  Scenario: A replace load reports the target emptied before any row, and keeps saying so
    Given the players
      | team    | name    |
      | Chiefs  | Mahomes |
      | Broncos | Nix     |
      | Chiefs  | Kelce   |
    When the players replace the target in a tracked run, reporting what was committed every 0 seconds
    Then the load succeeded
    And 3 commits were reported
    And the first commit reported emptied the target with 0 rows
    And every commit reported says the target was emptied and repeats to the same result
    And the target was emptied before any row was inserted

  @P0
  Scenario: A run that is not tracked loads as before and reports nothing
    Given the players
      | team    | name    |
      | Chiefs  | Mahomes |
      | Broncos | Nix     |
      | Chiefs  | Kelce   |
    When the players are inserted in an untracked run
    Then the load succeeded
    And no commit was reported
    And the destination loaded some rows

  @P0
  Scenario: An interval of 0 writes every commit
    Given 9 players of the Chiefs
    When the players are inserted in a tracked run, reporting what was committed every 0 seconds
    Then the load succeeded
    And more than 2 commits were reported
    And the last commit reported holds the rows the destination loaded

  @P0
  Scenario: A long interval writes the first commit and the final figure only
    Given 9 players of the Chiefs
    When the players are inserted in a tracked run, reporting what was committed every 3600 seconds
    Then the load succeeded
    And 2 commits were reported
    And the first commit reported holds fewer rows than the second
    And the last commit reported holds the rows the destination loaded

  @P0 @DataIntegrity
  Scenario: A long interval still writes the target emptied at once, before any row
    # The retry check reads whether the target was emptied, so that is never held back.
    Given 9 players of the Chiefs
    When the players replace the target in a tracked run, reporting what was committed every 3600 seconds
    Then the load succeeded
    And the first commit reported emptied the target with 0 rows
    And the last commit reported holds the rows the destination loaded
    And 2 commits were reported

  @P1
  Scenario: A negative interval is refused
    When a load destination is made to report what it committed every -1 seconds
    Then the destination is refused: the interval is out of range
