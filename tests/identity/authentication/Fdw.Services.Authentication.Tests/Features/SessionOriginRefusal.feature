@FDW-8861 @P0 @Security
Feature: A cookie write from an origin the Session service does not list is refused as that, not as a missing sign-in
  A signed-in browser that writes from an origin the Session service's AllowedOrigins does not list is refused by its OriginCheck.
  The person is signed in, so the answer must not say they are not: it is a 403 whose message states the origin and says to add it
  to AllowedOrigins. A request with no valid session is not refused for its origin and is still answered as not signed in.

  Background:
    Given a Session service that lists the origin "https://console.example"

  Scenario: A write from an unlisted origin is refused with its own message
    Given a browser holding a live session
    When the browser writes from the origin "http://127.0.0.1:5173"
    Then the write is not signed in
    And the host answers it with status 403
    And the answer's message states the origin "http://127.0.0.1:5173" and says to add it to AllowedOrigins

  Scenario: A write from a listed origin is let in
    Given a browser holding a live session
    When the browser writes from the origin "https://console.example"
    Then the write is signed in as the session's user
    And no refusal is recorded for the write

  Scenario: A write that sends no origin is refused with its own message
    Given a browser holding a live session
    When the browser writes and sends no origin
    Then the write is not signed in
    And the host answers it with status 403
    And the answer's message says the write must send an Origin header

  Scenario: A write with no session cookie is not refused for its origin
    Given a browser holding no session cookie
    When the browser writes from the origin "http://127.0.0.1:5173"
    Then the write is not signed in
    And no refusal is recorded for the write

  Scenario: A write whose session the store does not hold is not refused for its origin
    Given a browser holding a session the store does not hold
    When the browser writes from the origin "http://127.0.0.1:5173"
    Then the write is not signed in
    And no refusal is recorded for the write
