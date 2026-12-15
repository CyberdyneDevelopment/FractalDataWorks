@FDW-8295
Feature: A Federated or Graph data set keeps its federation options when it is saved and read
  A Federated data set, and a Graph one, may state its own value of a federation strategy option (FDW-6901). The configuration save writes the
  values with the data set, into data.DataSetFederationOption under the data set's current row; a later save replaces them, so a changed value is
  kept and a removed one is gone; and a read of the data set with its children gives them back.

  The steps run the real Federated and Graph data set providers, through the same calls the data set domain provider makes of them, in a real unit
  of work. The configuration store is held in memory and declares the data set tables with the keys ConfigurationDb declares.

  Scenario: A Federated data set that states no federation option is saved and read whole
    Given a Federated data set that states no federation option
    When it is saved
    Then the save succeeds
    And no federation option row is current
    When it is read with its children
    Then the read succeeds
    And the data set read states no federation option

  Scenario: A Federated data set's federation options are stored under its row and read back
    Given a Federated data set that states the federation options:
      | option           | value |
      | ReadsInParallel  | true  |
      | MaxParallelReads | 4     |
    When it is saved
    Then the save succeeds
    And the current federation option rows are, under the data set's current row:
      | option           | value |
      | ReadsInParallel  | true  |
      | MaxParallelReads | 4     |
    When it is read with its children
    Then the read succeeds
    And the data set read states the federation options:
      | option           | value |
      | ReadsInParallel  | true  |
      | MaxParallelReads | 4     |

  Scenario: A save that changes one option and leaves out another keeps only what it states
    Given a Federated data set that states the federation options:
      | option           | value |
      | ReadsInParallel  | true  |
      | MaxParallelReads | 4     |
    And it has been saved
    When it is saved again stating the federation options:
      | option           | value |
      | MaxParallelReads | 8     |
    Then the save succeeds
    And the current federation option rows are, under the data set's current row:
      | option           | value |
      | MaxParallelReads | 8     |
    When it is read with its children
    Then the read succeeds
    And the data set read states the federation options:
      | option           | value |
      | MaxParallelReads | 8     |

  Scenario: A Graph data set's federation options are stored under its row and read back
    Given a Graph data set that states the federation options:
      | option        | value |
      | OrdersSources | true  |
    When it is saved
    Then the save succeeds
    And the current federation option rows are, under the data set's current row:
      | option        | value |
      | OrdersSources | true  |
    When it is read with its children
    Then the read succeeds
    And the data set read states the federation options:
      | option        | value |
      | OrdersSources | true  |
