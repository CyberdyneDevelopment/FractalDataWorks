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

  # FDW-11068: the workspace's own link ends with its ownership.
  Scenario: The members of a workspace no longer read a data set it gave to an organization
    Given a workspace the writer and a person with no platform permission have joined as Contributors
    And a data set over the orders container, owned by the joined workspace
    And the person with no platform permission reads the data set through the joined workspace
    When the person who made the joined workspace gives the data set to the scenario organization
    Then the person with no platform permission reads no rows of the data set through the joined workspace

  Scenario: A data set cannot be given to an organization that is not there
    Given a workspace the writer and a person with no platform permission have joined as Contributors
    And a data set over the orders container, owned by the joined workspace
    When the person who made the joined workspace gives the data set to an organization that is not there
    Then the answer status is 404
    And the answer carries the code DATA-31688
    And the person with no platform permission still reads the data set through the joined workspace
