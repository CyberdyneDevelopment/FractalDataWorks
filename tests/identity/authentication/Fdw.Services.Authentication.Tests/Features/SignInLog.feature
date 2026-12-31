@FDW-2729 @FDW-9639 @P1 @Security
Feature: The log of sign-ins
  A sign-in is one new row in auth.UserSignIn (AuthDb), written as the system, with who was calling read from the request in hand when the sign-in was made;
  the last sign-ins are read from the view auth.UserLastSignIn for the people asked about, and a person's sign-ins a page at a time, newest first (FDW-2729).
  A sign-in only records, so the log is a generated buffered writer of the host (FDW-9639): the row is written after the request has gone on, and the host's
  stop drains it. The reads and the caller answer while their caller waits.

  Scenario: A sign-in is one new row in AuthDb written in the system scope
    When the person's sign-in into "Console" by "password-session" is recorded
    Then one row was inserted into auth.UserSignIn of the authentication state store, as the system
    And the row is the person's sign-in at its time into "Console" by "password-session", with an id of its own

  Scenario: A sign-in that issued a bearer token has no service name
    When the person's sign-in into "no service" by "token-exchange" is recorded
    Then the row names no service

  Scenario: A write that fails is logged with its own line, and the sign-in's caller is not told
    Given AuthDb refuses the row
    When the person's sign-in into "Console" by "password-session" is recorded
    Then the log logged the sign-in as not recorded, with its own line

  Scenario: Nobody asked about reads nothing
    When the last sign-ins of nobody are read
    Then nothing was read

  Scenario: The last sign-in of each person asked about is read from the view in the system scope
    Given the view holds the last sign-in of the person and none of the other
    When the last sign-ins of the person and the other are read
    Then the person's last sign-in is its time, the other has none, and the view auth.UserLastSignIn was read once for both, as the system

  Scenario: The last sign-in is read without the result cache
    When the last sign-ins of the person and the other are read
    Then the read did not use the result cache

  Scenario: A read that fails is reported as a failure and not as never signed in
    Given the view cannot be read
    When the last sign-ins of the person and the other are read
    Then the read of the last sign-ins is a failure

  @FDW-7125
  Scenario: A read that was cancelled is reported as cancelled and not as a failure or as never signed in
    Given the read of the view is cancelled
    When the last sign-ins of the person and the other are read
    Then the read of the last sign-ins is cancelled

  @P2
  Scenario: A sign-in records who was calling and names their browser and system
    Given the request in hand comes from "203.0.113.9" with the user agent "Edge on Windows"
    When the person's sign-in into "Console" by "password-session" is recorded
    Then the row keeps the address "203.0.113.9" and the user agent, and names the browser "Edge" and the system "Windows"

  @P2
  Scenario: A sign-in from a caller that is not known stores nothing for the caller
    When the person's sign-in into "no service" by "agent key" is recorded
    Then the row keeps nothing of the caller

  @P2
  Scenario: A user agent that names no known browser keeps the raw string and names nothing
    Given the request in hand comes from "198.51.100.4" with the user agent "curl/8.5.0"
    When the person's sign-in into "no service" by "personal access token" is recorded
    Then the row keeps the user agent "curl/8.5.0" and names no browser and no system

  @P2
  Scenario: A person's sign-ins are read newest first, a page at a time, from the table, without the result cache
    Given the table holds one sign-in of the person, into "Console" by "password-session", from Edge on Windows at "203.0.113.9"
    When the person's sign-ins are read from 20, at most 11
    Then the page holds the one sign-in, into "Console" by "password-session", from Edge on Windows at "203.0.113.9"
    And the table auth.UserSignIn was read once, for the person, newest first, from 20, at most 11, without the result cache, as the system

  @P2
  Scenario: A person who never signed in has an empty list
    When the person's sign-ins are read from 0, at most 10
    Then the page is empty

  @P2
  Scenario: A list that cannot be read is a failure and not an empty list
    Given the table cannot be read
    When the person's sign-ins are read from 0, at most 10
    Then the read of the page is a failure

  @P2 @FDW-7125
  Scenario: A list whose read was cancelled is reported as cancelled and not as a failure or as an empty list
    Given the read of the table is cancelled
    When the person's sign-ins are read from 0, at most 10
    Then the read of the page is cancelled

  Scenario: The log says who is calling as the request in hand says it, for the sign-in its caller records
    Given the request in hand comes from "203.0.113.9" with the user agent "curl/8.5.0"
    When the log is asked who is calling
    Then the log answers the request's address "203.0.113.9" and user agent "curl/8.5.0"

  Scenario: A sign-in's row is written after the host's drain, as the system with the caller read at the call, and a reader sees it
    Given the log of sign-ins is registered as the host registers it
    And the request in hand comes from "203.0.113.9" with the user agent "curl/8.5.0"
    When a caller signed in as "someone@example.com" makes the person's sign-in into "ApiKey" by "agent key" through the host's log
    And the host stops
    Then the row was written as the system, not as the caller
    And the row keeps the user agent "curl/8.5.0" and names no browser and no system
    And a reader of the person's sign-ins through the host's log sees the sign-in into "ApiKey" by "agent key" from "203.0.113.9"
    And the host's log holds nothing unwritten
