@FDW-11065
Feature: Giving a data set another owner requires the right to give it away
  A workspace that owns a data set lets its members read the rows. A person who may change data sets, and may add to a workspace, but may neither manage the data sets of
  the workspace that owns one nor grant it, cannot make that other workspace the owner.

  Scenario: A data set writer cannot give another workspace's data set to a workspace of their own
    Given a data set over the orders container, owned by a workspace the writer is no member of
    And a workspace the writer and a person with no platform permission have joined as Contributors
    When the writer makes the joined workspace the owner of the data set
    Then the answer status is 403
    And the answer carries the code DATA-101771
    And the person with no platform permission reads no rows of the data set through the joined workspace
