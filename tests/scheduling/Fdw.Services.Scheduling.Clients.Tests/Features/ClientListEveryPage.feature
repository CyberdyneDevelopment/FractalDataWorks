@FDW-8961 @Scheduling
Feature: A client's list call reads every page of a paged route
  The scheduler lists its schedules a page at a time and says in hasMore whether another page follows. A client's list call is the one read every client shares: it asks for the next
  page, from the count it has read, until the host says none follows, so the list a caller gets is the whole list and never the first page taken for it.

  Scenario: A list of three pages is read to its end
    Given the scheduler answers the schedules "alpha" and "beta", and says another page follows
    And the scheduler answers the schedules "gamma" and "delta" when asked from 2, and says another page follows
    And the scheduler answers the schedule "epsilon" when asked from 4, and says no page follows
    When the schedule client lists every schedule
    Then the schedule list holds "alpha, beta, gamma, delta, epsilon"
    And the scheduler was asked for "schedules", "schedules?skip=2" and "schedules?skip=4"

  Scenario: A host that ignores skip fails the list and is not read in a circle
    Given the scheduler answers the schedules "alpha" and "beta", and says another page follows
    And the scheduler answers the first page again when asked from 2
    When the schedule client lists every schedule
    Then the schedule list is refused
    And the scheduler was asked for "schedules" and "schedules?skip=2"
