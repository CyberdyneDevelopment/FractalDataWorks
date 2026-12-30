@FDW-8827 @P0 @Slots
Feature: A live copy that cannot reach its store does not start
  Before it listens, a live copy of the ETL host takes up the runs it accepted before it last stopped and makes its first sweep for lapsed claims. Both need the
  operational store. A copy that cannot do them does not start: the work gives back a failure that carries its own message first and the store's own failure after it,
  and the hosted service's StartAsync throws it, so the host stops before it listens (FDW-8827, FDW-9078). A standby copy does neither at start, so it starts with its store unreachable.

  Background:
    Given a run of "nightly-load" stored for this host, waiting to start

  Scenario: A live copy whose stored runs cannot be read fails its start work
    Given the copy's role says live
    And the stored runs cannot be read
    When the run executor starts
    Then the start work failed and its first message is "PIPELINERUN-22121"
    And the store's own failure "PIPELINERUN-72118" follows it
    And no run is taken up

  Scenario: A live copy whose stored runs can be read does its start work
    Given the copy's role says live
    When the run executor starts
    Then the start work was done
    And the run of "nightly-load" is taken up to start again

  Scenario: A standby copy whose store cannot be read still starts
    Given the copy's role says standby
    And the stored runs cannot be read
    When the run executor starts
    Then the start work was done
    And the stored runs were not read

  Scenario: A live copy whose first sweep fails fails its start work
    Given the copy's role says live
    And the claim procedure cannot be asked
    When the first sweep is made as the host starts
    Then the start work failed and its first message is "PIPELINERECOVERY-60890"
    And the store's own failure "PIPELINERUN-72118" follows it
    And the claim procedure was asked for the lapsed claims 1 time

  Scenario: A live copy whose first sweep works does its start work
    Given the copy's role says live
    When the first sweep is made as the host starts
    Then the start work was done
    And the claim procedure was asked for the lapsed claims 1 time
    And the first sweep was made as the system

  Scenario: A standby copy whose store cannot be reached makes no sweep and still starts
    Given the copy's role says standby
    And the claim procedure cannot be asked
    When the first sweep is made as the host starts
    Then the start work was done
    And the claim procedure was not asked for the lapsed claims

  Scenario: A sweep that fails after the host started does not end the sweeps
    Given the copy's role says live at the first two sweeps, and standby after them
    And the claim procedure can be asked at the first sweep only
    When the sweep has run twice
    Then the claim procedure was asked for the lapsed claims at least 2 times
