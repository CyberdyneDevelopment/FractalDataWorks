Feature: Saving a connection whose authentication holds an undeclared key
  A connection's authentication holds only the keys its authentication type declares (FDW-4607). A save is refused for a key
  outside them, and the refusal says whose key it is: one the request sends, or one the stored connection already holds, which
  the request clears by sending it blank (FDW-8468).

  Scenario: A SQL Server connection is saved back as it is read
    Given a stored SQL Server connection with Windows authentication and no authentication keys
    When the connection is saved back as it is read
    Then the connection is saved

  Scenario: A request that adds an undeclared key is refused for that key
    Given a stored SQL Server connection with Windows authentication and no authentication keys
    When an update sends the authentication key "Password" as "not-a-real-password"
    Then the update is refused with "CONNECTIONS-20003"
    And the caller is told "Password"
    And nothing says "not-a-real-password"

  Scenario: A stored undeclared key that the request does not send is refused as the stored connection's
    Given a stored SQL Server connection with Windows authentication whose authentication holds "Type" as "stored-type-value"
    When an update changes only the database to "OtherDb"
    Then the update is refused with "CONNECTIONS-20020"
    And the caller is told "Type"
    And the caller is told "blank"
    And nothing says "stored-type-value"

  Scenario: A stored undeclared key sent back as it is shown is refused as the stored connection's
    Given a stored SQL Server connection with Windows authentication whose authentication holds "Type" as "WindowsAuth"
    When the connection is saved back as it is read
    Then the update is refused with "CONNECTIONS-20020"
    And the caller is told "Type"

  Scenario: A stored undeclared key sent blank is cleared
    Given a stored SQL Server connection with Windows authentication whose authentication holds "Type" as "WindowsAuth"
    When an update sends the authentication key "Type" as ""
    Then the connection is saved
    And the saved connection's authentication key "Type" is blank

  Scenario: A request that adds a key is refused for its own key while the connection stores another
    Given a stored SQL Server connection with Windows authentication whose authentication holds "Type" as "WindowsAuth"
    When an update sends the authentication key "Password" as "not-a-real-password"
    Then the update is refused with "CONNECTIONS-20003"
    And the caller is told "Password"
    And nothing says "Type"

  Scenario: Changing the authentication type without clearing the old keys is refused as the stored connection's
    Given a stored SQL Server connection with SQL authentication for the user "app"
    When an update changes only the authentication type to "WindowsAuth"
    Then the update is refused with "CONNECTIONS-20020"
    And the caller is told "Username"

  Scenario: Creating a connection with an undeclared key is refused for that key
    When a SQL Server connection with Windows authentication is created with the authentication key "Password" as "not-a-real-password"
    Then the update is refused with "CONNECTIONS-20003"
    And the caller is told "Password"
