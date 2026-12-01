@FDW-8432 @P0 @Slots @nonparallelizable
Feature: A copy takes up only the runs its own slot accepted
  Recovery finds the stored runs by the host's application name, which both copies of an A/B slot app share. A store the
  copies share, or rows carried from the other slot's store after a swap, hold the other copy's runs too, and taking them up
  would start again, or close as interrupted, runs that copy is still running (FDW-8432). A run's slot is the one its
  metrics row states, written as the run is accepted. A row whose slot cannot be told is left as it is and said.

  Scenario: A copy on slot a takes up a run accepted on slot a
    Given this copy runs on slot "a"
    And a stored run of "nightly-load" waiting to start, accepted on slot "a"
    When the copy recovers its stored runs
    Then "nightly-load" is taken up
    And no stored run was removed

  Scenario: A copy on slot a leaves a run that the copy on slot b accepted and is running
    Given this copy runs on slot "a"
    And a stored run of "nightly-load" running when its host stopped, accepted on slot "b"
    When the copy recovers its stored runs
    Then the copy takes up no run
    And no stored run was removed
    And the copy said it left the run because slot "b" accepted it

  Scenario: A copy on a slot leaves a run whose slot is not recorded
    Given this copy runs on slot "a"
    And a stored run of "nightly-load" waiting to start, with no slot recorded
    When the copy recovers its stored runs
    Then the copy takes up no run
    And no stored run was removed
    And the copy said it left the run because its slot is not recorded

  Scenario: A host off a slot takes up the runs of the host as before
    Given this copy runs on no slot
    And a stored run of "nightly-load" waiting to start, accepted on slot "b"
    When the copy recovers its stored runs
    Then "nightly-load" is taken up
