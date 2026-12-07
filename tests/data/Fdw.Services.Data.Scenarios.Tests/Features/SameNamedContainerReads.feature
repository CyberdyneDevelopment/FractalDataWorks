@FDW-8945
Feature: A join and a union read the container of the path they state when two paths of one store hold a container of one name
  A container is identified in a store by its path and its name: the data makes a name unique within a path, not within the store (FDW-8880). A Compound data set
  states the path of each of its sources, and its join and its union read the container of that path. Before FDW-8945 a join target and a union branch stated a
  name only, so a name two paths hold was refused (MSSQL-21030, CMDDATA-22035) and a person with two such containers could read each but join or stack neither.

  The fixture is `Fixture/setup-same-name-data.sql`: in the scenario path KindSameRef (Id 1 and 2, symbols ONE and TWO) and KindSamePrice (two prices that point at the
  references 1 and 2), and in a second schema a KindSameRef of its own (UNO, DOS and a third row, TRES), named by FDW_SCENARIO_SAME_NAME_SCHEMA. Each scenario makes a
  data store of its own over the scenario connection, with the scenario path and a second path over that schema, and removes it.

  Background:
    Given a person who may read and change data sets
    And a data store of two paths that each hold a table KindSameRef, the first also holding KindSamePrice

  # Known limit of 1.8.1 (Release-Supervisor's ruling, FDW-8945): a data store builder addresses a container at its path's name, not its physical value
  # (PathValue), so the second path's table is read as [SameNameTwo] instead of its schema. The fix is the next minor's (FDW-9471), with a breaking step.
  @known-limit-FDW-8945
  Scenario: A join to the references of the second path reads the second path's symbols
    Given a Compound data set that joins the prices to the references of the second path
    Then reading the data set answers the two prices with the symbols of the second path

  Scenario: A join to the references of the first path reads the first path's symbols
    Given a Compound data set that joins the prices to the references of the first path
    Then reading the data set answers the two prices with the symbols of the first path

  Scenario: A join between the two containers of one name is refused by name
    Given a Compound data set that joins the references of the first path to the references of the second path
    When the person reads the rows of the data set
    Then the answer status is 400
    And the answer carries the code CMDDATA-22040

  # Known limit of 1.8.1 (Release-Supervisor's ruling, FDW-8945): a data store builder addresses a container at its path's name, not its physical value
  # (PathValue), so the second path's table is read as [SameNameTwo] instead of its schema. The fix is the next minor's (FDW-9471), with a breaking step.
  @known-limit-FDW-8945
  Scenario: A union of the references of both paths reads the rows of both
    Given a Compound data set that stacks the references of the first path and the references of the second path
    Then reading the data set answers the references of both paths
