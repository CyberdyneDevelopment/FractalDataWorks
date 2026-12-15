Feature: The map summary counts connections through the connection provider
  The summary totals a kind from its domain table, through the provider that owns the table (FDW-8515). The connection domain
  keeps its own record, so the summary reads the connection provider's list by that record's type.

  Scenario: The summary of everything counts the connections the connection table holds
    Given a connection table holding 4 connections
    When the map summary of everything is counted over the connection provider
    Then the map summary counts 4 connections

  Scenario: A connection table that cannot be read fails the summary with that failure
    Given a connection table that cannot be read
    When the map summary of everything is counted over the connection provider
    Then the map summary fails with the connection table's own failure
