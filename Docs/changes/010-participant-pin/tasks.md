# 010-participant-pin: Tasks

Ordered. Each task depends on the ones above it unless marked `[P]`
(parallel-safe).

Each task ends with a `Verified: <iso>` stamp once its **Verification** has
passed. A fully landed change additionally carries a `Landed: <iso>` line
directly under its H1.

Environment:

- Integration tests need a working Podman/Docker socket (Testcontainers).
- Hurl needs the API on `:5263` against a migrated local DB.
- Tasks 1–6 are in `findatime-api`; tasks 7–9 are in `findatime-ui`
  (branch from `develop`).
- Task 1 adds a migration: ask before applying it to any shared database.

## Task 1 — PIN and linked-guest model + persistence

**Depends on:** none

**Goal:** a participant can store a hashed PIN, lockout state and linked
guests.

**Work:**
- `Features/Events/Domain/ParticipantPinPolicy.cs`,
  `Features/Events/Domain/ParticipantGuest.cs`.
- `Participant`: `PinHash`, `HasPin`, `SetPin`, `PinFailedAttempts`,
  `PinLockoutCount`, `PinLockedUntil`, `IsPinLocked`,
  `RecordFailedPinAttempt`, `LinkedGuests`, `LinkGuest`, `IsOwnedBy`.
- `Event.FindParticipantByGuest`; `RemoveParticipant` uses it.
- `ParticipantFactory.CreateParticipant(..., PasscodeHash? pin = null)`.
- `DbContext` mapping (complex property `pin_hash`/`pin_salt`, owned
  `participant_guests` with PK, unique `(event_id, guest_id)`, index on
  `guest_id`, cascades); `EventRepository` includes `LinkedGuests`.
- Migration `AddParticipantPins`.
- Unit tests `ParticipantPinTests`: policy format (3, 4, 8, 9 digits,
  letters, spaces), lockout at 5th failure, doubling and 24 h cap, link resets
  counters, `IsOwnedBy` original/linked/other, `LinkGuest` idempotent.
- Integration test in `Infrastructure/`: PIN hash and links round-trip;
  deleting the participant deletes its links; a second link of the same guest
  in the same event violates the unique index.

**Acceptance criteria:**
- [x] Migration adds the four `participants` columns and `participant_guests`
  with its constraints; existing rows default to no PIN, no links.
- [x] Only the PBKDF2 hash and salt are persisted.
- [x] Lockout math matches REQ-009.

**Verification:**
- `dotnet build`
- `dotnet test tests/FindAtime.UnitTests --filter "ParticipantPinTests"`
- `dotnet test tests/FindAtime.IntegrationTests --filter "ParticipantPinPersistenceTests"`

## Task 2 — Ownership checks honor linked guests

**Depends on:** Task 1

**Goal:** REQ-007, REQ-013, REQ-014: a linked guest passes every check the
original guest passes.

**Work:**
- Use `IsOwnedBy` / `FindParticipantByGuest` in `JoinEvent`, `LeaveEvent`,
  `DeleteEvent`, `UpdateEventParams`, `SetAvailability`.
- Add the link-table predicate to `search_events.sql` and
  `get_participant_by_event_and_guest.sql`.
- Integration tests `LinkedGuestTests` (link through the repository, since the
  claim endpoint arrives in Task 5): linked guest resolves my participant,
  lists the event with the right organizer flag, sets availability, reads
  availabilities, cannot join again (409), leaving removes the participant
  for both guests (SC-007), organizer-linked guest updates params and deletes
  (SC-002); original guest still passes all of these.

**Acceptance criteria:**
- [x] All existing tests still pass.
- [x] `LinkedGuestTests` cover every check listed in REQ-007.

**Verification:**
- `dotnet test`

## Task 3 — Optional PIN on join and create

**Depends on:** Task 1

**Goal:** REQ-001, REQ-002, REQ-003.

**Work:**
- `JoinEventRequestParams.Pin?`, `CreateEventRequestParams.OrganizerPin?`;
  inline 400 `"pin must be 4 to 8 digits"` / `"organizerPin must be 4 to 8
  digits"` using `ParticipantPinPolicy.IsValidFormat`.
- `JoinEvent` / `CreateEvent` hash with `PasscodeHasher` and pass to the
  factory.
- Integration tests: join with and without PIN (SC-006), create with
  organizer PIN; stored hash verifies with `PasscodeHasher`.

**Acceptance criteria:**
- [x] Joining or creating without a PIN behaves exactly as before.
- [x] A PIN is stored hashed and verifies; malformed PINs are 400.

**Verification:**
- `dotnet test tests/FindAtime.IntegrationTests --filter "JoinEventTests|CreateEventTests"`

## Task 4 — List an event's participants [P with Task 3]

**Depends on:** Task 1

**Goal:** REQ-004, REQ-005 (listing).

**Work:**
- `get_event_participants.sql` (embedded resource in the csproj),
  `ReadEventService.GetParticipants`, `EventParticipantDto`.
- `ListEventParticipants` use case; register in both DI graphs.
- `GET /events/{publicId}/participants` with optional `X-Event-Passcode`;
  `ListEventParticipantsResponse` / `EventParticipantResponse`.
- Integration tests `ListEventParticipantsTests`: non-member sees everyone
  ordered by name with `hasPin` and `isOrganizer` (SC-003); protected event
  without/with wrong passcode → `InvalidPasscodeException`; unknown event →
  404.

**Acceptance criteria:**
- [x] Response carries id, name, `isOrganizer`, `hasPin` and nothing secret.

**Verification:**
- `dotnet test tests/FindAtime.IntegrationTests --filter "ListEventParticipantsTests"`

## Task 5 — Claim a participant with its PIN

**Depends on:** Task 2, Task 3

**Goal:** REQ-005 (claiming), REQ-006, REQ-008 to REQ-012, REQ-015.

**Work:**
- `InvalidPinException`, `PinNotSetException`, `PinLockedException` +
  `ExceptionHandler` mappings (401 `invalid_pin`, 409 `pin_not_set`, 429
  `pin_locked`).
- `ClaimParticipant` use case (order of checks as in design) with
  `TimeProvider`; register in both DI graphs.
- `POST /events/{publicId}/participants/{participantId}/claim`
  (`ClaimParticipantRequestParams { pin, passcode? }`,
  `ClaimParticipantResponse`), `.RequireRateLimiting(JoinRateLimitPolicy)`;
  inline 400 for bad uuid or PIN format.
- Integration tests `ClaimParticipantTests` with a fake `TimeProvider`:
  SC-001 (claim then act as participant from both guests), SC-003, SC-004
  (lockout, expiry, doubling, reset on success), SC-005, idempotent re-claim
  without PIN, unknown event / participant from another event → 404,
  protected event passcode rule, failed attempt is persisted.

**Acceptance criteria:**
- [x] Every REQ above has at least one test.
- [x] A wrong PIN increments the persisted counter even though the call fails.

**Verification:**
- `dotnet test tests/FindAtime.IntegrationTests --filter "ClaimParticipantTests"`

## Task 6 — Contract, docs and client

**Depends on:** Task 4, Task 5

**Goal:** wire-level contract is visible and checked; UI can consume it.

**Work:**
- `OpenApiDocumentTests`: new operations, `pin`/`organizerPin` optional
  fields, security requirement on both new endpoints.
- `events.hurl`: join with PIN; list participants; claim with wrong PIN
  (401), right PIN (200); claim participant without PIN (409); update the
  entries header.
- `make typescript-client`; publish the bumped package.

**Acceptance criteria:**
- [x] OpenAPI test and full suite pass.
- [x] `hurl --test` passes against a migrated local DB.

**Verification:**
- `dotnet test`
- `hurl --test src/FindAtime.Api/Features/Events/Api/events.hurl`

## Task 7 — UI: client, API wrappers, errors (findatime-ui)

**Depends on:** Task 6

**Goal:** the UI can list, claim and send PINs.

**Work:**
- Bump `@arompr/findatime-typescript-client`.
- `lib/api.ts`: `listEventParticipants`, `claimParticipant`, `pin` on join,
  `organizerPin` on create. `lib/errors.ts`: `invalid_pin`, `pin_locked`,
  `pin_not_set` messages.
- `features/event/queries.ts`: `useEventParticipants`, `useClaimParticipant`;
  join/create mutations accept an optional PIN.

**Acceptance criteria:**
- [x] Type check passes; existing flows unchanged.

**Verification:**
- `npm run build`

## Task 8 — UI: PIN opt-in on join and create [P with Task 9]

**Depends on:** Task 7

**Goal:** REQ-017.

**Work:**
- `components/ui/PinInput.tsx`, `features/event/components/PinOptIn.tsx`.
- `JoinEventForm` and `CreateEventModal` render `PinOptIn`; submit is
  disabled while the box is ticked and the PIN is not 4–8 digits.

**Acceptance criteria:**
- [x] Checkbox unchecked by default; PIN field only visible when checked.
- [x] Joining/creating with a PIN sends it; without, sends none.

**Verification:**
- `npm run build`
- Manual: join and create, with and without PIN, on desktop and a 390 px
  viewport.

## Task 9 — UI: "I'm already in this event" picker

**Depends on:** Task 7

**Goal:** REQ-016, REQ-018; SC-001 end to end.

**Work:**
- `components/ui/Avatar.tsx` (extracted from `ResponsesSummary`, which then
  reuses it).
- `JoinChooser.tsx`, `ClaimParticipantForm.tsx` as in design (radio-group
  cards, disabled "No PIN set", organizer tag, empty state, PIN step, error
  messages).
- `EventPage` not-joined branch and `HomePage` code flow render
  `JoinChooser`.

**Acceptance criteria:**
- [x] "I'm new here" is selected by default and is the current flow.
- [x] Claiming with the right PIN shows the calendar as that participant;
  wrong PIN and lockout show their messages.
- [x] Cards are keyboard-selectable (arrow keys within the group, Enter).

**Verification:**
- `npm run build`
- Manual: join on one browser profile with a PIN, then claim from a second
  profile (and a 390 px viewport); edit availability from both.
