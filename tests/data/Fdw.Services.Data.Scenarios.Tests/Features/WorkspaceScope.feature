@FDW-10412
Feature: The lists of data sets, connections and pipelines are narrowed to one workspace
  A workspace has a link to each thing in it. The three lists take ?workspace= and answer only the things the workspace has a link to, for a person who may view the workspace.
  A data set and a pipeline are made in a workspace. A connection is attached to one.

  Scenario Outline: A thing in a workspace is listed under it
    Given a workspace the person of a <kind> may change
    And a <kind> of the scenario in the workspace
    Then the list of the workspace holds the <kind>
    And the list of the workspace and the app "data-portal" does not hold the <kind>
    When the <kind> is put in the app "data-portal"
    Then the list of the workspace and the app "data-portal" holds the <kind>

    Examples:
      | kind       |
      | data set   |
      | connection |
      | pipeline   |

  Scenario Outline: A thing that is not in a workspace is not listed under it
    Given a workspace the person of a <kind> may change
    And a <kind> of the scenario
    Then the list of the workspace does not hold the <kind>

    Examples:
      | kind       |
      | data set   |
      | connection |
      | pipeline   |

  Scenario Outline: A list narrowed to a workspace that is not there is refused
    When the list of the <kind> kind is asked for a workspace that is not there
    Then the answer status is 404
    And the answer carries the code Workspaces-30003

    Examples:
      | kind       |
      | data set   |
      | connection |
      | pipeline   |

  Scenario Outline: A workspace a person may not view is answered as one that is not there
    Given a closed workspace of another person
    When the list of the <kind> kind is asked for the closed workspace
    Then the answer status is 404
    And the answer carries the code Workspaces-30003

    Examples:
      | kind     |
      | data set |
      | pipeline |

  Scenario: A connection is attached to a workspace and detached from it
    Given a workspace the person of a connection may change
    And a connection of the scenario
    When the connection is attached to the workspace
    Then the workspace holds the connection under its own name
    And the list of the workspace holds the connection
    When the connection is detached from the workspace
    Then the workspace holds no connection
    And the list of the workspace does not hold the connection

  Scenario: A deleted connection leaves its workspace
    Given a workspace the person of a connection may change
    And a connection of the scenario in the workspace
    When the connection is deleted
    Then the workspace holds no connection
