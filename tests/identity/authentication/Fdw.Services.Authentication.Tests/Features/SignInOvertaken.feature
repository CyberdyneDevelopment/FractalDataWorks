@FDW-8503 @P0 @Security
Feature: A sign-in overtaken by an access change is refused
  A change to a user's access is stored first, and then the sign-ins the user has are ended. A sign-in that read the access before the
  change and is issued after that ending would keep the old access. So after a token or a session is issued, the moment its access was read
  is compared with the endings: when the user's sign-ins were ended at or after that moment, the credential is not given out.

  Background:
    Given the user "dana" with the access "old"
    And the user "noor" with the access "old"

  Scenario Outline: A change while the sign-in reads the access refuses it
    Given the access of "dana" is changed while the sign-in reads it
    When "dana" signs in for a <credential>
    Then the sign-in is refused as overtaken
    And no sign-in is recorded

    Examples:
      | credential |
      | token      |
      | session    |

  Scenario: A change while a flow waits after reading the access refuses it when it resumes
    Given the flow waits after the access is read
    And "dana" signs in for a token
    And the access of "dana" is changed
    When the sign-in is resumed
    Then the sign-in is refused as overtaken
    And no sign-in is recorded

  Scenario: A change during an external provider's sign-in, before the access is read, does not refuse it
    Given the flow sends the user to an external provider first
    And "dana" signs in for a token
    And the access of "dana" is changed
    When the sign-in is resumed
    Then the sign-in succeeds with the access "new"
    And the token is accepted

  Scenario: A change after a sign-in ends it when it is used
    Given "dana" signs in for a token
    And "dana" signs in for a session
    When the access of "dana" is changed
    Then the token is refused
    And the session is refused

  Scenario Outline: A cut-off still being written when the sign-in is checked ends what was issued
    Given the access of "dana" is changed while the sign-in reads it, and the cut-off is written slowly
    And "dana" signs in for a <credential>
    When the cut-off has been written
    Then the <credential> is refused

    Examples:
      | credential |
      | token      |
      | session    |

  Scenario: Another user's change does not refuse a sign-in
    Given the access of "noor" is changed while the sign-in reads it
    When "dana" signs in for a token
    Then the sign-in succeeds with the access "old"
    And the token is accepted

  Scenario: With the check switched off, an overtaken sign-in is issued
    Given the check after issue is switched off
    And the access of "dana" is changed while the sign-in reads it
    When "dana" signs in for a token
    Then the sign-in succeeds with the access "old"

  Scenario: Ended sign-ins that cannot be read fail the sign-in as the host's fault
    Given the ended sign-ins cannot be read
    When "dana" signs in for a token
    Then the sign-in fails as the host's fault, keeping the store's code "MSSQL-70000"
    And no sign-in is recorded

  Scenario: A suspended sign-in stored without the moment its access was read is refused
    Given a suspended sign-in of "dana" stored without the moment its access was read
    When the sign-in is resumed
    Then the sign-in is refused because the moment its access was read is not recorded

  Scenario: A session whose sign-ins stand forwards a delegation token
    Given "dana" signs in for a session
    And a request with the session has been accepted
    When the request calls another host
    Then a token is forwarded

  Scenario: A session ended after its request was accepted forwards no delegation token
    Given "dana" signs in for a session
    And a request with the session has been accepted
    And the access of "dana" is changed
    When the request calls another host
    Then no token is forwarded, because the sign-in was overtaken

  Scenario: A role session started from a session whose sign-ins stand is started
    Given "dana" signs in for a session
    And a request with the session has been accepted
    When the request starts to act with the role "Analyst"
    Then the role session is started

  Scenario: A role session started from a session ended after its request was accepted is refused
    Given "dana" signs in for a session
    And a request with the session has been accepted
    And the access of "dana" is changed
    When the request starts to act with the role "Analyst"
    Then the role session is refused as overtaken
    And no cookie is set
