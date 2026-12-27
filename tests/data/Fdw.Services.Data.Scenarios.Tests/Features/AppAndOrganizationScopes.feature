@FDW-10001
Feature: Data sets, connections and pipelines are scoped to an app and to an organization
  A data set, a connection or a pipeline can be in several apps: PATCH /{kind}/{Name}/apps/{App} puts it in one or takes it out, and GET /{kind}/{Name}/apps answers the ones
  it is in. It belongs to one organization, or to its tenant as a whole. The three lists take ?app= and ?organizationId= and answer only what is in both.

  The app is the seeded Data Portal (slug data-portal), which the scenarios' tenant has. The organization is the one FDW_SCENARIO_ORGANIZATION states.

  Scenario Outline: A thing put in an app is listed under the app until it is taken out
    Given a <kind> of the scenario
    Then the <kind> is in no app
    And the list of the app "data-portal" does not hold the <kind>
    When the <kind> is put in the app "data-portal"
    Then the <kind> is in the app "Data Portal" only
    And the list of the app "data-portal" holds the <kind>
    And the list of the app "Data Portal" holds the <kind>
    When the <kind> is put in the app "data-portal"
    Then the <kind> is in the app "Data Portal" only
    When the <kind> is taken out of the app "data-portal"
    Then the <kind> is in no app
    And the list of the app "data-portal" does not hold the <kind>

    Examples:
      | kind       |
      | data set   |
      | connection |
      | pipeline   |

  Scenario Outline: A thing made again under a deleted one's name is in no app
    Given a <kind> of the scenario
    And the <kind> is put in the app "data-portal"
    When the <kind> is deleted and made again under its name
    Then the <kind> is in no app
    And the list of the app "data-portal" does not hold the <kind>

    Examples:
      | kind       |
      | data set   |
      | connection |
      | pipeline   |

  Scenario Outline: A thing made again under a deleted one's name is put in an app at once
    Given a <kind> of the scenario
    And the <kind> is put in the app "data-portal"
    When the <kind> is deleted and made again under its name
    And the <kind> is put in the app "data-portal"
    Then the list of the app "data-portal" holds the <kind>

    Examples:
      | kind       |
      | data set   |
      | connection |
      | pipeline   |

  Scenario Outline: A request that cannot be carried out is refused, and the thing stays in no app
    Given a <kind> of the scenario
    When the <kind> is asked into the app "scenario-no-such-app"
    Then the answer status is 404
    And the answer carries the code APPS-31320
    When the <kind> is sent to the app "data-portal" with no word on whether it goes in or out
    Then the answer status is 400
    And the answer carries the code APPENDPOINTS-21312
    When a person who may not change a <kind> asks it into the app "data-portal"
    Then the answer status is 403
    And the <kind> is in no app

    Examples:
      | kind       |
      | data set   |
      | connection |
      | pipeline   |

  Scenario Outline: The apps of a thing that is not there are refused
    When the apps of a <kind> that is not there are asked for
    Then the answer status is 404
    And the answer carries the code APPENDPOINTS-31311

    Examples:
      | kind       |
      | data set   |
      | connection |
      | pipeline   |

  Scenario Outline: A list narrowed to an app that is not there, or to an organization that is no id, is refused
    When the list of the <kind> kind is asked for the app "scenario-no-such-app"
    Then the answer status is 404
    And the answer carries the code APPS-31320
    When the list of the <kind> kind is asked for the organization "not-an-id"
    Then the answer status is 400

    Examples:
      | kind       |
      | data set   |
      | connection |
      | pipeline   |

  Scenario Outline: A thing made in an organization is listed under it and under no other
    Given a <kind> of the scenario made in the scenario organization
    Then the list of the scenario organization holds the <kind>
    And the list of an organization that holds nothing does not hold the <kind>
    And the list of the scenario organization and the app "data-portal" does not hold the <kind>
    When the <kind> is put in the app "data-portal"
    Then the list of the scenario organization and the app "data-portal" holds the <kind>
    And the list of an organization that holds nothing and the app "data-portal" does not hold the <kind>

    Examples:
      | kind       |
      | data set   |
      | connection |
      | pipeline   |

  Scenario: A connection is given to an organization and back to its tenant
    Given a connection of the scenario
    Then the list of the scenario organization does not hold the connection
    When the connection is given to the scenario organization
    Then the answer status is 200
    And the connection is the scenario organization's
    And the list of the scenario organization holds the connection
    When the connection is given back to its whole tenant
    Then the answer status is 200
    And the connection is no organization's
    And the list of the scenario organization does not hold the connection

  Scenario: A connection's move that states neither an organization nor the whole tenant, or both, is refused
    Given a connection of the scenario
    When the connection's move states nothing
    Then the answer status is 400
    And the answer carries the code ENDPOINTS6-21008
    When the connection's move states both the scenario organization and the whole tenant
    Then the answer status is 400
    And the answer carries the code ENDPOINTS6-21008
    And the connection is no organization's

  Scenario: A connection is not given to an organization that is not there, or by a person who may not change it
    Given a connection of the scenario
    When the connection is given to an organization that is not there
    Then the answer status is 404
    When a person who may not change a connection gives it to the scenario organization
    Then the answer status is 403
    And the connection is no organization's
