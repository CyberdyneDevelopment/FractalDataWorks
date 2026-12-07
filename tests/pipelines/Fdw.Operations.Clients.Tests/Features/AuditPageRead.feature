@FDW-8961 @Operations
Feature: A client call that states its page reads that one page
  A person who reads the audit trail asks for a page by its skip and its take. The client sends that page and reads that page: the host may say another follows (hasMore), and the
  client does not go on to read it, since the caller chose the page. Every other client list call reads every page (FDW-8961); this one says that it reads one.

  Scenario: The audit call reads the one page it asks for though the host says another follows
    Given the host answers the audit records "first" and "second", and says another page follows
    When the audit records from 10, taking 2, are read
    Then the audit records listed are "first, second"
    And the host was asked once for "audit?skip=10&take=2"

  Scenario: The executions call reads the one page it asks for though the host says another follows
    Given the host answers the executions "first" and "second", and says another page follows
    When the executions from 20, taking 2, are read
    Then the executions listed are "first, second"
    And the host was asked once for "executions?skip=20&take=2"
