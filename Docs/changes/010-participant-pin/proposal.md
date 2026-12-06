# 010-participant-pin: Proposal

## Goal

Let a person who already joined an event continue as that same participant on
another device, by choosing their name in the event and entering a PIN they
chose (optionally) when they joined or created the event. No account, no
email, no SMS, no running cost.

## Scope

In scope:
- Optional 4–8 digit PIN when joining an event and when creating one (for the
  organizer participant), stored only as a salted PBKDF2 hash, like event
  passcodes.
- List an event's participants (name, organizer flag, whether a PIN is set) to
  a guest who has not joined, so the UI can show "who are you?" cards.
- Claim a participant with its PIN: the calling guest is linked to that
  participant and from then on acts as it (availability, my events, organizer
  rights), alongside the original device.
- Brute-force protection: per-IP rate limit and per-participant lockout.
- UI (`findatime-ui`): a join screen with two clear choices, "I'm new here"
  (default, current flow plus an opt-in "Protect my spot with a PIN" checkbox)
  and "I'm already in this event" (participant card picker, then PIN entry);
  the same PIN opt-in on the create-event modal.
- Spec, design, Hurl, OpenAPI and TypeScript client updates.

Out of scope:
- Adding, changing or removing a PIN after joining (follow-up).
- Bringing a guest's other events along when claiming one participant.
- Unlinking a device, listing linked devices.
- Accounts, passkeys, email or social login.

## Rationale

People mostly switch between laptop and phone without having both at hand, so
any flow that needs the original device fails. A per-event name + PIN is the
simplest thing people already know from group-scheduling tools, costs nothing
to run and collects no personal data. Linking (rather than moving) the
participant keeps every device working, and keeping the PIN per event bounds
what a guessed PIN can expose to a single event.
