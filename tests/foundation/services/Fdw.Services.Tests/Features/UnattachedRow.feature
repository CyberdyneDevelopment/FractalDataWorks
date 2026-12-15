@FDW-8360 @P1 @Configuration
Feature: A list leaves out the one member nothing is attached under, when its domain says so
  A member whose implementation nothing is registered under (a kind a host no longer runs) cannot be composed. A domain that says its lists tolerate it
  leaves that member out of a list, reports its refusal with the code, and returns every other member. A domain that does not say so refuses the whole list,
  as before (FDW-3906). Reading, changing or deleting that one member is refused either way.

  The steps run the real provider base over a store held in memory.

  Scenario Outline: A tolerant domain leaves out the member it cannot compose and reports it
    Given a domain that leaves out unattached members, holding "alpha", "beta" and "gamma"
    And "beta" has an implementation nothing is attached under
    When the members are read <how>
    Then the read holds "alpha, gamma"
    And the read reports the refusal of "beta" with the code "SERVICES-61006"

    Examples:
      | how              |
      | as a whole list  |
      | as a page        |
      | as every member  |
      | by skip and take |
      | by their ids     |
      | as a find        |

  Scenario Outline: A domain that does not say so refuses the whole read
    Given a domain that refuses a list holding an unattached member, holding "alpha", "beta" and "gamma"
    And "beta" has an implementation nothing is attached under
    When the members are read <how>
    Then the read is refused with the code "SERVICES-61006"

    Examples:
      | how              |
      | as a whole list  |
      | as a page        |
      | as every member  |
      | by skip and take |
      | by their ids     |
      | as a find        |

  Scenario: A tolerant domain still refuses a read of the one unattached member
    Given a domain that leaves out unattached members, holding "alpha", "beta" and "gamma"
    And "beta" has an implementation nothing is attached under
    When "beta" is read by its name
    Then the read is refused with the code "SERVICES-61006"

  Scenario: A tolerant domain with nothing unattached reports nothing
    Given a domain that leaves out unattached members, holding "alpha", "beta" and "gamma"
    When the members are read as a whole list
    Then the read holds "alpha, beta, gamma"
    And the read reports no refusal
