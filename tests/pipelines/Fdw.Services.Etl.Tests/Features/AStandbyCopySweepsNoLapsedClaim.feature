@FDW-8432 @P0 @Slots
Feature: A standby copy sweeps no lapsed claim
  The sweep of runs carried out at once asks the claim procedure, at start and then every renewal interval, for the claims
  whose lease has passed; the procedure deletes those rows in the store both copies of an A/B slot app share. Only the live
  copy sweeps (FDW-8432), and only the live copy settles the lapsed claims it was answered, because every claim call is
  answered every lapsed row of any copy. It asks the copy's role before every sweep, because a swap changes a running
  copy's role.

  Scenario: A live copy sweeps the lapsed claims
    Given the copy's role says live at the first two sweeps, and standby after them
    When the sweep has run twice
    Then the claim procedure was asked for the lapsed claims 2 times

  Scenario: A host with no slot file sweeps as it did before
    Given the host declares no slot file
    When the sweep has run twice
    Then the claim procedure was asked for the lapsed claims at least 2 times

  Scenario: A standby copy sweeps nothing
    Given the copy's role says standby
    When the sweep has run twice
    Then the claim procedure was not asked for the lapsed claims
    And the sweep said for every pass that it skipped it because the copy is standby

  Scenario: A copy whose role cannot be read sweeps nothing
    Given the copy's role cannot be read
    When the sweep has run twice
    Then the claim procedure was not asked for the lapsed claims
    And the sweep said for every pass that it skipped it because the role is unknown

  Scenario: The role is asked before every sweep, so a swap starts the sweeps
    Given the copy's role says standby at the first sweep, live at the second, and standby after them
    When the sweep has run twice
    Then the claim procedure was asked for the lapsed claims 1 time
