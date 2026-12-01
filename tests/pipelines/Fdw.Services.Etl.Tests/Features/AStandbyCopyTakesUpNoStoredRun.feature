@FDW-8432 @P0 @Slots
Feature: A standby copy takes up no stored run
  As the run executor starts, it takes up the runs stored for its host and starts them again, and it closes those that
  were running as interrupted. Both copies of an app on A/B slots are the same host by name, so a standby copy would take
  up the live copy's runs (FDW-8432). It takes them up only when it is live as it starts. A run that a request starts
  later goes through the executor's queue as before, on either copy: nothing here asks the role for it.

  Background:
    Given a run of "nightly-load" stored for this host, waiting to start

  Scenario: A live copy takes up the runs stored for its host
    Given the copy's role says live
    When the run executor starts
    Then the stored runs were read once
    And the run of "nightly-load" is taken up to start again

  Scenario: A host with no slot file takes up the runs stored for it as it did before
    Given the host declares no slot file
    When the run executor starts
    Then the stored runs were read once
    And the run of "nightly-load" is taken up to start again

  Scenario: A standby copy takes up nothing
    Given the copy's role says standby
    When the run executor starts
    Then the stored runs were not read
    And no run is taken up
    And the executor said it took up nothing because the copy is standby

  Scenario: A copy whose role cannot be read takes up nothing
    Given the copy's role cannot be read
    When the run executor starts
    Then the stored runs were not read
    And no run is taken up
    And the executor said it took up nothing because the role is unknown
