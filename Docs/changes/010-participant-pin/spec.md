# 010-participant-pin: Spec

## Requirements

### REQ-001: Optional PIN on join
WHEN a guest joins an event with a `pin` THEN THE SYSTEM SHALL create the
participant with that PIN, persisting only a salted hash of it. WHEN no `pin`
is given THEN THE SYSTEM SHALL create the participant without a PIN, as today.

### REQ-002: Optional PIN on create
WHEN a guest creates an event with an `organizerPin` THEN THE SYSTEM SHALL give
the organizer participant that PIN, persisting only a salted hash of it.

### REQ-003: PIN format
WHEN a `pin` or `organizerPin` is present and is not 4 to 8 ASCII digits THEN
THE SYSTEM SHALL respond `400` and create nothing.

### REQ-004: List an event's participants
WHEN an authenticated guest lists the participants of an event THEN THE SYSTEM
SHALL return every participant's id, name, whether they are the organizer and
whether they have a PIN, ordered by name, whether or not the caller has joined.
The response SHALL never contain a PIN, a PIN hash or a guest id.

### REQ-005: Passcode-protected events
WHEN the event is passcode-protected THEN THE SYSTEM SHALL require the correct
event passcode to list participants or to claim one, and SHALL respond
`403 invalid_passcode` otherwise.

### REQ-006: Claim a participant with its PIN
WHEN an authenticated guest claims a participant of an event with the correct
PIN THEN THE SYSTEM SHALL link the caller's guest to that participant and
return the participant's id and name.

### REQ-007: A linked guest acts as the participant
WHEN a guest is linked to a participant THEN THE SYSTEM SHALL treat that guest
exactly like the participant's original guest: resolving "my participant",
listing the event in "my events" (with the organizer flag), setting the
participant's availability, reading the event's availability, leaving, and,
for the organizer participant, updating params and deleting the event. The
original guest keeps all of this.

### REQ-008: Wrong PIN
WHEN the PIN does not match THEN THE SYSTEM SHALL respond `403 invalid_pin`,
link nothing, and count one failed attempt against the participant.

### REQ-009: Lockout
WHEN a participant reaches 5 consecutive failed PIN attempts THEN THE SYSTEM
SHALL reject every claim of that participant with `429 pin_locked`, even with
the correct PIN, for 15 minutes; each further lockout of the same participant
SHALL double that duration, up to 24 hours. A successful claim resets the
attempt count and the lockout duration.

### REQ-010: Participant without a PIN
WHEN the claimed participant has no PIN THEN THE SYSTEM SHALL respond
`409 pin_not_set` and link nothing.

### REQ-011: Caller already in the event
WHEN the caller is already the claimed participant (original or linked guest)
THEN THE SYSTEM SHALL respond as a successful claim without checking the PIN.
WHEN the caller is a different participant of the same event THEN THE SYSTEM
SHALL respond `409 participant_already_joined`.

### REQ-012: Unknown targets
WHEN the event does not exist THEN THE SYSTEM SHALL respond
`404 event_not_found`; WHEN the participant is not part of that event THEN
`404 participant_not_found`.

### REQ-013: Joining a second time
WHEN a guest linked to a participant of an event tries to join that event
THEN THE SYSTEM SHALL respond `409 participant_already_joined`, as for the
original guest.

### REQ-014: Leaving
WHEN any guest of a participant (original or linked) leaves the event THEN
THE SYSTEM SHALL remove the participant, its availability and all its links;
the organizer still cannot leave.

### REQ-015: Rate limiting
WHEN a client IP exceeds `RateLimiting:JoinsPerMinute` across join and claim
requests THEN THE SYSTEM SHALL respond `429 rate_limited`.

### REQ-016: UI: two clear ways in
WHEN a guest who has not joined opens an event (from the event link or the
home page code flow) THEN THE UI SHALL offer "I'm new here" (selected by
default) and "I'm already in this event".

### REQ-017: UI: opt-in PIN
WHEN joining as new or creating an event THEN THE UI SHALL show a "Protect my
spot with a PIN" checkbox, unchecked by default, and SHALL show the PIN field
only when it is checked.

### REQ-018: UI: participant cards
WHEN "I'm already in this event" is chosen THEN THE UI SHALL show one card per
participant (initials, name, organizer tag); cards without a PIN SHALL be shown
disabled with "No PIN set"; selecting a card SHALL ask for the PIN and, on
success, open the event as that participant.

## Scenarios

### SC-001: Phone gets back in
GIVEN Anna joined event E on her laptop with PIN `4821` WHEN she opens E's link
on her phone, chooses "I'm already in this event", picks "Anna" and enters
`4821` THEN she sees E's calendar with her saved availability, and both laptop
and phone can edit it.

### SC-002: Organizer keeps their rights
GIVEN the organizer created E with an organizer PIN WHEN they claim their
participant from another device THEN that device can change E's settings and
delete E, and E is listed as "organizer" in its "my events".

### SC-003: No PIN, no claim
GIVEN Ben joined E without a PIN WHEN anyone lists E's participants THEN Ben is
listed with `hasPin = false`, and claiming Ben returns `409 pin_not_set`.

### SC-004: Guessing is stopped
GIVEN Cara has a PIN WHEN 5 wrong PINs are sent for Cara THEN the 6th attempt,
even with the right PIN, returns `429 pin_locked`; after 15 minutes the right
PIN succeeds. If instead 5 more wrong PINs follow the first lockout, the next
lockout lasts 30 minutes.

### SC-005: Already joined as someone else
GIVEN guest G joined E as "Dan" WHEN G claims "Anna" THEN
`409 participant_already_joined`.

### SC-006: Default join is unchanged
GIVEN a new guest WHEN they join E with only a name THEN they are a participant
without a PIN, exactly as before this change.

### SC-007: Leaving from the phone
GIVEN Anna's phone is linked to her participant WHEN she leaves E from the
phone THEN Anna is no longer in E on either device.

## Acceptance Criteria

- [ ] Join and create accept an optional 4–8 digit PIN; anything else is 400.
- [ ] Only a PBKDF2 salted hash of the PIN is stored (same scheme as passcodes).
- [ ] `GET /events/{publicId}/participants` lists id, name, organizer flag and
  `hasPin` to any authenticated guest, and requires the passcode on protected
  events.
- [ ] Claiming with the right PIN links the caller; the caller then passes
  every participant and organizer check; the original guest still does.
- [ ] Wrong PIN → 403 `invalid_pin`; 5 consecutive failures → 429 `pin_locked`
  for 15 minutes, doubling per further lockout up to 24 h; success resets both.
- [ ] No PIN → 409 `pin_not_set`; caller already another participant → 409.
- [ ] Join and claim share the per-IP `join` rate limit.
- [ ] UI join screen offers "I'm new here" (default) and "I'm already in this
  event" with participant cards and PIN entry; PIN field appears only when the
  opt-in checkbox is ticked, on join and on create.
- [ ] OpenAPI document, Hurl file, TypeScript client and events spec/design are
  updated.
