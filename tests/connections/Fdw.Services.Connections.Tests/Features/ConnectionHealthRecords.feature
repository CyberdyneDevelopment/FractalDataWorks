@FDW-9639 @Connections @P0
Feature: A connection test's health record is buffered
  A connection test answers with its probe's own result and reads nothing back, so its record in the connection's health history goes through the generated
  buffered writer of IConnectionHealthRecords, a writer of the host (BufferScopes.Host, FDW-9639): each record is written in a DI scope of its own after the
  test has answered, as the system acting in the tenant the test was made in, and the host drains it when it stops.

  Scenario: A connection test's record is written after the host's drain, under the tenant the test was made in, and a reader sees it
    Given the connection health records writer is registered as the host registers it
    When a test of the connection "Warehouse" made in the tenant "96390000-0000-0000-0000-0000000000aa" records that it is healthy
    And the host stops
    Then a reader of the connection's health history sees "Warehouse" healthy
    And the record was written as the system acting in the tenant "96390000-0000-0000-0000-0000000000aa"
    And the host's writer holds nothing unwritten
