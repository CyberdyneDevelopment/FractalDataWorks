@FDW-8516
Feature: A data set converted to a Graph data set reads the same rows
  A data set converted to a Graph data set keeps its fields and its content. Every field of it is answered, under its own name, with the value it had: the fields a
  Simple data set renames, and the fields of the right side of a joined one. A conversion that cannot keep something is refused by name and changes nothing.
  Before FDW-8516 a converted data set answered no field whose name differed from the column that fed it, and no right-side field of a join, and said nothing.

  The fixture is `Fixture/setup-convert-data.sql` and `Fixture/setup-convert-configuration.sql`: the tables KindConvLeft and KindConvRight, five rows each, with the
  columns Id, K1, K2 and LV (left) or RV (right). Joined on K1 and K2 they give two rows: the left rows 1 and 5 with the right rows 1 and 4.

  A Federated data set combines its sources in memory and does not page in the store (FDW-876, FDW-884), so the row route refuses a page of it before the conversion
  (DATA-20004). Its scenario compares the rows after the conversion with the rows the fixture holds, which are the same rows a Compound data set over the same two
  tables answers before it.

  The union scenario (FDW-8882): the Federated union of the two tables answers the ten rows of both, each under the names Id, K1, K2 and V. Before FDW-8882 the
  conversion was refused 400 DATA-21414 because it gave the union component a batch size its component type does not take.

  The stored filters scenario (FDW-8657): the store leaves out a row whose K2 is null for "K2 is not 'a'" (SQL's <> is unknown for a null), so the left rows
  kept are 2 and 5, and "K1 is not 4" leaves row 2. Before FDW-8657 the converted data set also answered row 4, whose K2 is null.

  Background:
    Given a person who may read and change data sets

  Scenario: A Simple data set that renames its fields reads the same rows after it is converted
    Given a Simple data set whose fields LId, LK1, LK2 and LV read the columns Id, K1, K2 and LV of the left table
    And the rows of the data set are read
    When the person converts the data set to a Graph data set
    Then the answer status is 200
    And the data set is a "Graph" data set
    And reading the data set answers the rows it answered before
    And reading the data set answers the five rows of the left table under the names LId, LK1, LK2 and LV

  @FDW-8657
  Scenario: A Simple data set whose stored filters are a text not-equal and a number not-equal reads the same rows after it is converted
    Given a Simple data set whose fields LId, LK1, LK2 and LV read the columns Id, K1, K2 and LV of the left table, keeping the rows whose LK2 is not "a" and LK1 is not 4
    And the rows of the data set are read
    When the person converts the data set to a Graph data set
    Then the answer status is 200
    And the data set is a "Graph" data set
    And reading the data set answers the rows it answered before
    And reading the data set answers only the second row of the left table

  Scenario: A Compound data set that joins on two column pairs reads the same rows after it is converted
    Given a Compound data set that joins the left table to the right table on K1 and K2
    And the rows of the data set are read
    When the person converts the data set to a Graph data set
    Then the answer status is 200
    And the data set is a "Graph" data set
    And reading the data set answers the rows it answered before
    And reading the data set answers the two joined rows with the fields of both sides

  Scenario: A Federated data set that joins two data stores reads the joined rows after it is converted
    Given a second data store over the same connection holds the right table
    And a Federated data set that joins the left table to the right table on K1 and K2
    When the person converts the data set to a Graph data set
    Then the answer status is 200
    And the data set is a "Graph" data set
    And reading the data set answers the two joined rows with the fields of both sides

  @FDW-8882
  Scenario: A Federated data set that unions two data stores reads the rows of both after it is converted
    Given a second data store over the same connection holds the right table
    And a Federated data set that unions the left table and the right table into the fields Id, K1, K2 and V
    When the person converts the data set to a Graph data set
    Then the answer status is 200
    And the data set is a "Graph" data set
    And reading the data set answers the ten rows of both tables under the names Id, K1, K2 and V

  Scenario: A Federated Full join whose two sides map the same field is refused and the data set stays as it was
    Given a second data store over the same connection holds the right table
    And a Federated data set that joins the left table to the right table by a Full join on the one field K1 that both sides map
    When the person converts the data set to a Graph data set
    Then the answer status is 400
    And the answer carries the code DATASETS-20040
    And the answer lists "the field 'K1' is mapped by both sides"
    And the data set is a "Federated" data set

  Scenario: A Graph data set made by hand with a field fed under another name answers it
    Given a Graph data set made by hand over the left table whose field LId is fed by the output field Id
    Then reading the data set answers the five rows of the left table under the names LId and LV
