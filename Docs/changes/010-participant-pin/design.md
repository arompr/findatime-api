# 010-participant-pin: Design

## Summary

A participant can carry an optional PIN (hashed exactly like event passcodes)
and can be owned by more than one guest. The participant's original guest stays
in `participants.guest_id`; extra devices are rows in a new
`participant_guests` link table owned by the `Participant` entity. Every
"is this guest that participant?" decision moves behind one domain method,
`Participant.IsOwnedBy(GuestId)`, and the two read-side SQL lookups learn the
link table. Two endpoints are added: list participants (for the picker) and
claim a participant with its PIN. The UI gets a two-choice join screen.

## Changes

### Persistence (migration `AddParticipantPins`, additive)

```
participants
  + pin_hash            bytea        NULL
  + pin_salt            bytea        NULL
  + pin_failed_attempts integer      NOT NULL DEFAULT 0
  + pin_locked_until    timestamptz  NULL
  + pin_lockout_count   integer      NOT NULL DEFAULT 0

participant_guests                              (new)
  - participant_id  uuid  FK participants(id) ON DELETE CASCADE
  - event_id        uuid  FK events(id) ON DELETE CASCADE
  - guest_id        uuid
  - linked_at       timestamptz
  PK (participant_id, guest_id)
  UNIQUE (event_id, guest_id)
  INDEX (guest_id)
```

- `pin_hash`/`pin_salt` map through an EF complex property of type
  `PasscodeHash`, the same way `events.passcode_hash`/`passcode_salt` do.
- `event_id` is denormalized onto the link so the database enforces "a guest
  is at most one linked participant per event". A guest that is a participant's
  original guest *and* linked elsewhere in the same event cannot be expressed as
  one constraint across two tables; the `Event` aggregate checks it (it is always
  loaded whole before a join or a claim). A unique violation on insert is
  reported as `ParticipantAlreadyJoinedException`.
- No FK from `participant_guests.guest_id` to `guests.id`, for the same reason
  as `participants.guest_id` (legacy ids, see identity design).
- Existing rows: no PIN, no links. No backfill.

### Domain (`Features/Events/Domain/`)

- `ParticipantPinPolicy`: `MinLength = 4`, `MaxLength = 8`, digits only,
  `MaxFailedAttempts = 5`, `BaseLockout = 15 min`, `MaxLockout = 24 h`,
  `LockoutFor(int lockoutCount)` (15 min doubled per previous lockout,
  capped at 24 h), `IsValidFormat(string)`.
- `ParticipantGuest` (owned by `Participant`, table `participant_guests`):
  `GuestId`, `EventId`, `LinkedAt`.
- `Participant` gains:
  - `PasscodeHash? PinHash`, `bool HasPin`, `SetPin(PasscodeHash)`.
  - `int PinFailedAttempts`, `DateTimeOffset? PinLockedUntil`,
    `bool IsPinLocked(DateTimeOffset now)`,
    `int PinLockoutCount`,
    `RecordFailedPinAttempt(DateTimeOffset now)` (at the 5th consecutive
    failure sets `PinLockedUntil = now + LockoutFor(PinLockoutCount)`,
    increments `PinLockoutCount` and resets the attempt counter).
  - `IReadOnlyCollection<ParticipantGuest> LinkedGuests`,
    `LinkGuest(GuestId, DateTimeOffset now)` (idempotent; resets failed
    attempts, the lockout count and the lock).
  - `bool IsOwnedBy(GuestId)` → original guest or any linked guest.
- `Event` gains `FindParticipantByGuest(GuestId)` (uses `IsOwnedBy`);
  `RemoveParticipant(GuestId)` uses it, so a linked guest removes the whole
  participant (links cascade).
- `ParticipantFactory.CreateParticipant` takes an optional `PasscodeHash? pin`.

The hashing itself stays in Infra: the existing `PasscodeHasher`
(PBKDF2-SHA256, 100k iterations, 16-byte salt) hashes and verifies PINs. A
4–8 digit PIN is low-entropy, so the slow salted hash plus the lockout is what
makes an offline or online guess expensive; that is exactly the passcode
situation, hence reuse rather than a new scheme.

### Ownership checks move to `IsOwnedBy`

Replace `participant.GuestId == caller` with `participant.IsOwnedBy(caller)` /
`event.FindParticipantByGuest(caller)` in `JoinEvent` (duplicate check),
`LeaveEvent`, `DeleteEvent`, `UpdateEventParams` (organizer check) and
`SetAvailability`. Read side, both queries get the same predicate:

```sql
WHERE p.guest_id = @guestId
   OR EXISTS (SELECT 1 FROM participant_guests pg
              WHERE pg.participant_id = p.id AND pg.guest_id = @guestId)
```

in `search_events.sql` (my events, organizer flag) and
`get_participant_by_event_and_guest.sql` (my participant; membership checks of
both availability reads). `EventRepository` includes
`Participants.LinkedGuests`.

### Application (`Features/Events/Application/`)

- `CreateEvent.Execute(..., string? organizerPin)` and
  `JoinEvent.Execute(..., string? pin)`: hash with `PasscodeHasher` when
  present and pass to the factory. Format validation stays in the endpoint
  (request-shape rule).
- `ListEventParticipants.Execute(publicId, passcode?)`: loads the event
  through `EventRepository` for the 404 and passcode check (same rule as
  `JoinEvent`), then reads the list with Dapper
  (`ReadEventService.GetParticipants`, `get_event_participants.sql`:
  id, name, `organizer_participant_id = p.id AS is_organizer`,
  `pin_hash IS NOT NULL AS has_pin`, ordered by name). Not membership-gated:
  the picker is shown before joining.
- `ClaimParticipant.Execute(publicId, participantId, guestId, pin, passcode?)`,
  using `TimeProvider` like `RecordGuestActivity`:
  1. event missing → `EventNotFoundException` (404);
  2. protected and passcode wrong → `InvalidPasscodeException` (403);
  3. participant not in event → `ParticipantNotFoundException` (404);
  4. `participant.IsOwnedBy(caller)` → return it (idempotent, no PIN check);
  5. `event.FindParticipantByGuest(caller)` is another participant →
     `ParticipantAlreadyJoinedException` (409);
  6. no PIN → `PinNotSetException` (409);
  7. `IsPinLocked(now)` → `PinLockedException` (429);
  8. wrong PIN → `RecordFailedPinAttempt(now)`, **save**, then
     `InvalidPinException` (403);
  9. `LinkGuest(caller, now)`, save, return `{ participantId, name }`.
- New exceptions under `Application/Exceptions/`, mapped in
  `ExceptionHandler`: `InvalidPinException` → 403 `invalid_pin`,
  `PinNotSetException` → 409 `pin_not_set`, `PinLockedException` → 429
  `pin_locked`.
- Steps 7 to 9 run under a row lock on the participant
  (`EventRepository.LockParticipant`: `SELECT … FOR NO KEY UPDATE`, then a
  reload of its PIN state), so concurrent claims on one participant
  serialize and every wrong guess is counted. A plain read-modify-write let
  parallel guesses all read the same count and bypass the lockout; the per-IP
  rate limit does not stop guesses spread across IPs. `NO KEY` keeps inserts
  that reference the participant (availabilities, `participant_guests`)
  unblocked. Claims on the same participant queue for about one PBKDF2
  verify each.
- The claim endpoint owns the transaction:
  `.WithTransaction(commitOn: typeof(InvalidPinException))`
  (`Common/Transactions`). It commits when the handler returns and rolls back
  when it throws, except for `InvalidPinException`, which is committed so the
  failed attempt sticks and then rethrown (Spring's `noRollbackFor`).
  `LockParticipant` throws if no transaction is open. Integration tests, which
  call use cases directly, wrap the claim in the same `TransactionRunner`.
- `EventRepository.Save` turns a Postgres unique violation into
  `DuplicateRecordException` (`Common/`), so `ClaimParticipant` maps a
  concurrent link to `ParticipantAlreadyJoinedException` without referencing
  EF or Npgsql.

### API contract

- `POST /events`: body gains optional `organizerPin`.
- `POST /events/{publicId}/join`: body gains optional `pin`.
  Both: 400 `"pin must be 4 to 8 digits"` (inline) when present and invalid.
- New `GET /events/{publicId}/participants` (auth required, any guest):
  optional header `X-Event-Passcode` for protected events (kept out of the
  URL, consistent with 009). 200
  `{ participants: [{ participantId, name, isOrganizer, hasPin }] }`;
  401 (`unauthorized`), 403 (`invalid_passcode`), 404.
- New `POST /events/{publicId}/participants/{participantId}/claim`
  (auth required, `join` rate-limit policy): body `{ pin, passcode? }`.
  200 `{ participantId, name }`; 400 (bad uuid / pin format), 401
  (`unauthorized`), 403 (`invalid_passcode` | `invalid_pin`), 404, 409
  (`pin_not_set` | `participant_already_joined`), 429
  (`pin_locked` | `rate_limited`).
- Records: `ListEventParticipantsResponse`, `EventParticipantResponse`,
  `ClaimParticipantRequestParams`, `ClaimParticipantResponse`.
- Join and claim share the `join` policy's per-IP window, so guesses and
  joins draw from one budget.
- Wrong passcode and wrong PIN are 403, not 401. 401 is reserved for
  guest-token authentication (`unauthorized`): the UI treats any 401 as "this
  device's guest token is unknown", drops the token, issues a new guest and
  retries. A mistyped PIN or passcode answered with 401 would wipe the
  device's identity and, for claim, count the failed attempt twice. The caller
  is authenticated but the secret it supplied does not grant access, which is
  what 403 means. Join, list participants and claim declare both 401 and 403.
- The passcode rule (unprotected, or a non-empty passcode that verifies
  against the stored hash) lives in one place, `Event.AcceptsPasscode(passcode,
  PasscodeHasher)`; join, list participants and claim call it and throw
  `InvalidPasscodeException` themselves.

### UI (`findatime-ui`, from `develop`)

- `lib/api.ts`: `listEventParticipants`, `claimParticipant`; `pin` on join and
  `organizerPin` on create. `lib/errors.ts`: messages for `invalid_pin`
  ("That PIN doesn't match."), `pin_locked` ("Too many wrong tries. Try again
  in 15 minutes."), `pin_not_set`.
- `features/event/queries.ts`: `useEventParticipants(publicId)` (enabled only
  when "already in" is chosen), `useClaimParticipant` (on success invalidates
  my-participant, my-events and availability queries, like join).
- Components:
  - `components/ui/PinInput.tsx`: numeric text input
    (`inputMode="numeric"`, `pattern="[0-9]*"`, `maxLength=8`,
    `autoComplete="off"`).
  - `features/event/components/PinOptIn.tsx`: "Protect my spot with a PIN"
    checkbox, unchecked by default; reveals `PinInput` with the hint "Use it
    to get back in from another device." Used by `JoinEventForm` and
    `CreateEventModal`.
  - `features/event/components/JoinChooser.tsx`: two large option cards
    ("I'm new here" selected by default, "I'm already in this event"),
    rendering `JoinEventForm` or `ClaimParticipantForm` under them.
  - `features/event/components/ClaimParticipantForm.tsx`: radio-group grid of
    participant cards (initials avatar, name, "Organizer" tag; disabled with
    "No PIN set" when `hasPin` is false), then `PinInput` + "Continue".
    Empty state: "No one here has set a PIN yet."
  - Extract `initials()`/avatar from `ResponsesSummary` into a shared
    `components/ui/Avatar.tsx` so cards and badges look the same.
- `EventPage` (not-joined branch) and `HomePage` (code flow, name step) render
  `JoinChooser` instead of `JoinEventForm` directly.
- The UI does not collect event passcodes today (it sends `passcode: null`);
  it keeps doing so. Protected events in the UI stay as they are.

## Migration / Rollout

1. Apply `AddParticipantPins` (additive; safe before the deploy).
2. Deploy the API. Old clients keep working: new fields are optional and the
   new endpoints are unused.
3. Regenerate and publish the TypeScript client (`make typescript-client`),
   bump it in `findatime-ui`.
4. Deploy the UI.
5. Archive: fold into `Docs/specs/events/{requirements,spec,design}.md` and
   note `participant_guests` in `Docs/specs/identity/design.md`.

## Risks / follow-ups

- A 4-digit PIN has 10,000 values. A flat 15-minute lockout would allow
  480 guesses a day per participant (all 10,000 in about 3 weeks), which is
  why lockouts double up to 24 h: after the first few hours an attacker gets 5
  guesses a day, so exhausting one participant's 4-digit space takes years,
  and the per-IP limit applies on top. Up to 8 digits is allowed for
  cautious users.
- The flip side: someone guessing at a participant can lock its owner out of
  *claiming* (not out of their existing devices) for up to 24 h. Acceptable for
  a convenience feature; revisit if abused.
- Participants who joined before this change, or skipped the PIN, cannot be
  claimed until "add a PIN later" exists (follow-up).
- Duplicate names in one event are allowed; cards show the organizer tag to
  help tell people apart.
