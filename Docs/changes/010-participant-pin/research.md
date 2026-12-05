# 010-participant-pin: Research

## Goal in one line

Let a person get back into an event they already joined from another device
(typically their phone, without the original device at hand) by picking their
name and entering a PIN they optionally set when joining.

## Tech stack

.NET 11 minimal APIs, EF Core + Npgsql (writes), Dapper over embedded SQL
(reads), PostgreSQL 18. xunit unit tests, Testcontainers integration tests,
Hurl scratch files. UI: `findatime-ui` (Vite + React 19, TanStack Query,
generated `@arompr/findatime-typescript-client`).

## Relevant modules

API (`src/FindAtime.Api/`):
- `Features/Events/Domain/{Event,Participant,ParticipantFactory}.cs` — a
  participant belongs to one event and has exactly one `GuestId`;
  `participants (event_id, guest_id)` is unique. The organizer is identified by
  `events.organizer_participant_id`, not by a guest id.
- `Features/Events/Domain/Passcode/*`, `Infra/PasscodeHasher.cs` — PBKDF2-SHA256
  (100k iterations, 16-byte salt, 32-byte hash), stored as `passcode_hash` /
  `passcode_salt` through an EF complex property. This is the "encrypted like
  is currently done" scheme to reuse for PINs.
- `Features/Events/Application/{CreateEvent,JoinEvent,LeaveEvent,DeleteEvent,UpdateEventParams}.cs`
  and `Features/Availability/Application/SetAvailability.cs` — every
  ownership/organizer check compares `participant.GuestId` to the caller.
- `Features/Events/Infra/Read/search_events.sql`,
  `Features/Availability/Infra/Read/get_participant_by_event_and_guest.sql` —
  read-side "which participant is this guest" lookups (my events, my
  participant, membership checks for availability reads).
- `Features/Identity/*` — one server-issued guest token per browser
  (`Authorization: Guest <token>`). A new device is a new guest.
- `Program.cs` — per-IP fixed-window rate limit policy `join`.
- `Common/ExceptionHandler.cs` — exception → status + error code dictionary.

UI (`findatime-ui`, branch `develop`):
- `src/features/event/EventPage.tsx` — not-joined branch renders
  `JoinEventForm` (name only).
- `src/features/home/HomePage.tsx` — join-by-code flow, then the same
  `JoinEventForm`.
- `src/features/home/components/CreateEventModal.tsx` — event name +
  organizer name.
- `src/features/event/components/ResponsesSummary.tsx` — initials avatars,
  reusable look for participant cards.
- `src/lib/{api,errors}.ts` — endpoint wrappers and error-code messages.

## Existing patterns

- Secrets are only stored hashed; PBKDF2 for low-entropy human secrets
  (passcodes), SHA-256 for high-entropy tokens.
- Expected failures are application exceptions mapped in one dictionary;
  request-shape validation is inline `Results.BadRequest`.
- Request/response records live in `Api/`; use cases return DTOs.
- Two DI graphs (composition + integration test fixture).

## Feature spec summary

Events: a guest creates an event and becomes its organizer participant; other
guests join with a name (and the event passcode when protected), leave, and
only the organizer updates params or deletes. Availability: a participant
replaces their own ranges; only participants read an event's availability.
Identity (009): one guest token per browser; cross-device access is explicitly
out of scope and noted as future work.

Consequence today: opening an event on a second device creates a second
guest who can only join again as a new, duplicate participant.

## Options considered (brainstorm in thread)

- Device link code / QR — rejected: needs the original device at hand.
- Email magic link — rejected: not "no strings", adds sending cost.
- Passkeys — possible later, not chosen now.
- **Name + optional PIN per event (chosen)** — familiar pattern, zero running
  cost, no personal data.

## Open questions (decided in this change, revisit on review)

- Claiming moves or shares the participant? → **shares**: the new device's
  guest is linked to the participant; the original device keeps access.
- Participants without a PIN in the picker? → listed but not selectable.
- PIN format? → 4 to 8 digits.
- Brute force? → per-IP `join` rate limit **plus** a per-participant lockout
  (5 wrong PINs → locked 15 minutes, doubling per further lockout up to 24 h).
- Organizer PIN? → yes, optional on create, so organizers can get back their
  organizer rights on another device.
- Passcode-protected events? → listing and claiming require the passcode, like
  joining.
- Adding or changing a PIN after joining? → out of scope (follow-up).
