@FDW-10579
Feature: A new tenant starts with roles, so its people can make a second organization
  The default organization of a new tenant gets a copy of the roles of the global tenant's default organization. Nobody writes a role in these scenarios.

  Scenario: The first administrator of a new tenant makes a second organization
    Given a platform administrator makes a person, and a tenant with that person as its first administrator
    Then the tenant's default organization has the roles of the global tenant's default organization
    When the first administrator makes a second organization with the roles of the first
    Then the answer status is 201
    And the second organization has the roles of the global tenant's default organization

  Scenario: Making a tenant gives the global tenant no role
    Given the roles of the global tenant's default organization are read
    When a platform administrator makes a person, and a tenant with that person as its first administrator
    Then the global tenant's default organization has the roles it had
