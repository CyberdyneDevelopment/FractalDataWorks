@FDW-9487
Feature: Configuration writes made at the same time neither deadlock nor lose a write
  Round 9 of the 1.9 scenarios had three requests end as deadlock victims on data.DataSet. Each answered 503 (MSSQL-81000).
  - In each cycle, a data set create held its new row and read the workspace configuration.
  - A promotion of the workspace held the workspace's new version and read the data set by name.
  ConfigurationDb now has READ_COMMITTED_SNAPSHOT on, so a read takes no lock and waits on no other request's open write.
  A write that another write got ahead of is now refused:
  - A create of a name another create made first answers 409, already exists.
  - A change to a version another change replaced first answers 409.
  None of these is retried.

  These scenarios send the writes together, many times over, on a started host, and assert what the host answers. The questions a red answers:
  - Does any create, promotion or update still answer 503 or 504 (a deadlock or a timeout), or carry MSSQL-81000?
  - Do two creates of one name sent at once make one data set and answer one 201 and one 409, never two 201s?
  - Does a read made after an update answered read what the update wrote?
  - Do updates of one data set sent at once each answer 200 or 409, with at least one 200 each round, and leave the data set as one of the 200s wrote it?
  - Do display name updates of one data set sent at once, each of which writes a new version of its domain row, refuse every loser with 409 SERVICES-42025
    and leave the data set, under its own id, as one of the 200s wrote it?
  - Do kind changes of different data sets sent at once each answer 200, with no deadlock on data.DataSet (FDW-10448)?
  - Does an update and a delete of one data set sent at once leave it whole: either deleted and not read, or kept and read?

  Background:
    Given a person who may promote items
    And a Data development workspace as the source and a Data workspace as the target

  Scenario: Data set creates and promotions run together over many rounds without a 503
    When 10 rounds each promote a data set from the source into the target while 4 data sets are created in the source and the target
    Then no answer was 503 or 504 and none carried MSSQL-81000
    And every create answered 201 and every promotion answered 200

  Scenario: One name created twice at the same moment makes one data set
    When 10 rounds each create one new data set name twice at the same moment
    Then no answer was 503 or 504 and none carried MSSQL-81000
    And each round answered one 201 and one 409 that says the data set already exists
    And each name reads as the one data set its 201 made

  Scenario: A read made after an update answered reads what the update wrote
    Given a data set owned by the source workspace over the orders container
    When 10 rounds each update the data set's description while 4 data sets are created, then read the data set
    Then no answer was 503 or 504 and none carried MSSQL-81000
    And every update answered 200 and the read after it answered the description it wrote

  Scenario: Updates of one data set sent at the same moment leave it as one of them wrote it
    Given a data set owned by the source workspace over the orders container
    When 10 rounds each send 4 updates of the data set's description at the same moment, then read the data set
    Then no answer was 503 or 504 and none carried MSSQL-81000
    And every update answered 200 or 409, and each round had at least one update that answered 200
    And each round's read answers the description of an update of that round that answered 200

  Scenario: An update and a delete of one data set sent at the same moment leave it deleted or kept, never half
    When 10 rounds each make a data set in the source, then send an update and a delete of it at the same moment, then read it
    Then no answer was 503 or 504 and none carried MSSQL-81000
    And every delete answered 200, 204 or 409 and every update answered 200, 404 or 409
    And each data set whose delete answered 200 or 204 reads as not found, and each other one reads as found

  # A change of kind writes the data set's domain row in place. Before FDW-10448 that UPDATE scanned data.DataSet and locked other data sets' rows.
  Scenario: Kind changes of different data sets sent at the same moment do not wait on each other's rows
    When 10 rounds each make 4 data sets of one source in the source, then add a second source to each at the same moment, then read them
    Then no answer was 503 or 504 and none carried MSSQL-81000
    And every kind change answered 200 and its data set reads as a "Compound" data set

  # A data set's domain row (data.DataSet) carries two list fields, DisplayName and Abbreviation: DataSetDomainConfiguration's properties beyond
  # DomainConfiguration's. An update that changes one writes a new version of the domain row (CurrentDomainRow): it retires the implementation rows under the
  # version it read, retires that version and inserts the next. An update that read the version another update has since replaced retires that newer
  # version instead, and RetiredTheReadVersion refuses it with 42025.
  Scenario: Display name updates of one data set sent at the same moment re-version its domain row with one winner
    Given a data set owned by the source workspace over the orders container
    When 10 rounds each send 4 updates of the data set's display name at the same moment, then read the data set
    Then no answer was 503 or 504 and none carried MSSQL-81000
    And every update answered 200 or 409, and each round had at least one update that answered 200
    And every update that answered 409 carries SERVICES-42025, and at least one update of the rounds answered it
    And each round's read answers the data set's own id and the display name of an update of that round that answered 200
