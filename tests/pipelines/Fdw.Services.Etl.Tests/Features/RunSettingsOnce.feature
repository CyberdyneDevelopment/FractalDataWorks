@FDW-9639 @FDW-6140 @Etl @P0
Feature: A run reads its settings once, when it starts
  A graph run reads the settings it runs with once, when it starts, and its steps use what it read (FDW-9639): how long the stream of a run kept for
  its person keeps its pieces (RunStreamRetentionSeconds) is read once and carried on the run's identity, so the start and the end of each step write
  their pieces without reading a setting. A run whose retention is not set to a positive number does not start, and says why; no retention is assumed.

  Scenario: A run reads its settings once, and every step's pieces carry what it read
    Given the settings state that a run's stream keeps its pieces for 3600 seconds
    When a run for a person starts and runs the steps "fetch, shape, send"
    Then the settings were read once
    And the run's stream was given 6 pieces, each carrying a retention of 3600 seconds

  Scenario: A run whose stream's retention is not set is refused, and says so
    Given the settings state no retention for a run's stream
    When a run for a person starts
    Then the run is refused naming "RunStreamRetentionSeconds"
    And the run said once that its stream's retention is not set
