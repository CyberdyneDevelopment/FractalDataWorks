@FDW-7441 @FDW-8294 @FDW-8332 @nonparallelizable
Feature: A thing with no implementation row fails only the list page that shows it, and only to a person who may see it
  A workspace, connection or data set whose row is current but whose implementation row is missing cannot be shown. The list fails the page that would show it, with
  SERVICES-91006, and nothing else: a person who may not view it, and a page that does not hold it, are answered as if it were not there.

  The damaged workspace and connection are made by the fixture before the run (see the README): each has a name that sorts after every name the scenarios make.

  Background:
    Given a person who may read and change the configuration lists

  @damaged-workspace
  Scenario: A person who may not view the damaged workspace is answered without it, by search, by id and with the total
    When a person who holds no permission searches the workspace list for the name of the damaged workspace taking 5 with the total
    Then the list answers 0 of a total of 0 and says no more follow
    When a person who holds no permission asks the workspace list for the damaged workspace by its id with the total
    Then the list answers 0 of a total of 0 and says no more follow

  @damaged-workspace
  Scenario: A person who may view the damaged workspace is refused the page that shows it
    When the person searches the workspace list for the name of the damaged workspace
    Then the answer carries the code SERVICES-91006

  @damaged-workspace
  Scenario: A page of workspaces that does not hold the damaged one is answered, and its total counts the damaged one
    Given the workspace "first" with no description
    And the workspace "second" with no description
    When the person asks the workspace list for "first", "second" and the damaged workspace by their ids, taking 2 with the total
    Then the list answers 2 of a total of 3 and says more follow
    When the person asks the workspace list for "first", "second" and the damaged workspace by their ids, skipping 2 and taking 2 with the total
    Then the answer carries the code SERVICES-91006

  @damaged-connection
  Scenario: A tagged connection with no implementation row fails only the page of the tagged list that holds it
    Given the connection "first" with no description
    And the connection "second" with no description
    And the connections "first" and "second" carry the fixture tag
    When the person asks the connection list for the fixture tag taking 2
    Then the list answers 2 of a total of 3 and says more follow
    When the person asks the connection list for the fixture tag skipping 2 and taking 2
    Then the answer carries the code SERVICES-91006

  @damaged-connection
  Scenario: A connection with no implementation row that does not carry the tag does not fail the tagged list
    Given the connection "first" with no description
    And the connection "second" with no description
    And the connections "first" and "second" carry the fixture tag
    And the damaged connection does not carry the fixture tag
    When the person asks the connection list for the fixture tag taking 5
    Then the list answers 2 of a total of 2 and says no more follow

  @damaged-dataset
  Scenario: A data set with no implementation row fails only the page of the list that holds it
    Given a data set "first" with no description
    And a data set "second" with no description
    When the person asks the data set list for "first", "second" and the damaged data set by their ids, taking 2
    Then the answer holds 2 data sets of a total of 3 and says more follow
    When the person asks the data set list for "first", "second" and the damaged data set by their ids, skipping 2 and taking 2
    Then the answer carries the code SERVICES-91006

  @damaged-dataset
  Scenario: Asked for a kind, the list still fails only the page that holds the data set with no implementation row
    Given a data set "first" with no description
    And a data set "second" with no description
    When the person asks the data set list for "first", "second" and the damaged data set by their ids, of the kind "Simple", taking 2
    Then the answer holds 2 data sets of a total of 3 and says more follow
    When the person asks the data set list for "first", "second" and the damaged data set by their ids, of the kind "Simple", skipping 2 and taking 2
    Then the answer carries the code SERVICES-91006

  @damaged-dataset
  Scenario: A tagged data set with no implementation row fails only the page of the tagged list that holds it
    Given a data set "first" with no description
    And a data set "second" with no description
    And the data sets "first", "second" and the damaged data set carry the fixture tag
    When the person asks the data set list for the fixture tag taking 2
    Then the answer holds 2 data sets of a total of 3 and says more follow
    When the person asks the data set list for the fixture tag skipping 2 and taking 2
    Then the answer carries the code SERVICES-91006

  @broken-parts
  Scenario: A data set whose description is broken fails only the page that shows its description
    Given a data set "first" with no description
    And a data set "second" with no description
    And the data set whose description the fixture broke
    When the person asks the data set list for "first", "second" and the broken data set by their ids, taking 2
    Then the answer holds 2 data sets of a total of 3 and says more follow
    When the person asks the data set list for "first", "second" and the broken data set by their ids, skipping 2 and taking 2
    Then the answer carries the code Descriptions-91400
    When the person asks the data set list for "first", "second" and the broken data set by their ids without descriptions, skipping 2 and taking 2
    Then the answer holds 1 data sets of a total of 3 and says no more follow
