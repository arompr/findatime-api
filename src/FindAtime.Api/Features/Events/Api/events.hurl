# Findatime - Events REST scratch file.
# Run: hurl --test src/FindAtime.Api/Features/Events/Api/events.hurl
#
# Inspect a single request: hurl --to-entry N <file> runs entries 1..N, reuses
# the captures made by the earlier entries, and prints only the last response
# body. (--from-entry N alone cannot be used for id-dependent entries: their ids
# come from captures in the entries before them.)
#
# Entries:
#   1  POST   /guests                        (organizer token)
#   2  POST   /guests                        (participant token)
#   3  POST   /guests                        (PIN participant token)
#   4  POST   /guests                        (second device token)
#   5  POST   /events
#   6  GET    /events                        (the caller's events)
#   7  GET    /events/{publicId}             (public, no token)
#   8  PUT    /events/{publicId}/params      (organizer; timezone, intervalMinutes, dayStartHour, dayEndHour required)
#   9  PUT    /events/{publicId}/params      (inverted day window -> 400 invalid_day_window)
#  10  POST   /events/{publicId}/join
#  11  POST   /events/{publicId}/join        (with a PIN)
#  12  POST   /events/{publicId}/join        (malformed PIN -> 400)
#  13  GET    /events/{publicId}/participants (second device, not joined: the "who are you?" list)
#  14  POST   /events/{publicId}/participants/{participantId}/claim  (wrong PIN -> 401 invalid_pin)
#  15  POST   /events/{publicId}/participants/{participantId}/claim  (participant without PIN -> 409 pin_not_set)
#  16  POST   /events/{publicId}/participants/{participantId}/claim  (right PIN -> 200)
#  17  GET    /events/{publicId}/participant (second device now resolves to the claimed participant)
#  18  PUT    /events/{publicId}/params      (participant, not organizer -> 403)
#  19  DELETE /events/{publicId}             (participant, not organizer -> 403)
#  20  POST   /events/{publicId}/leave
#  21  DELETE /events/{publicId}             (no token -> 401)
#  22  DELETE /events/{publicId}             (organizer only -> 204)
#  23  GET    /events/{publicId}             (assert 404 after delete)
#
# Every call except GET /events/{publicId} authenticates with
# `Authorization: Guest <token>`; tokens come from POST /guests and are captured
# below. Ids created by earlier calls (the event's publicId and the
# participant's id) are captured from responses and reused below.

POST {{baseUrl}}/guests
[Options]
variable: baseUrl="http://localhost:5263"

HTTP 201
[Captures]
organizerToken: jsonpath "$.guestToken"

POST {{baseUrl}}/guests

HTTP 201
[Captures]
participantToken: jsonpath "$.guestToken"

POST {{baseUrl}}/guests

HTTP 201
[Captures]
pinParticipantToken: jsonpath "$.guestToken"

POST {{baseUrl}}/guests

HTTP 201
[Captures]
secondDeviceToken: jsonpath "$.guestToken"

POST {{baseUrl}}/events
Authorization: Guest {{organizerToken}}
{
    "name": "Saturday Night Local",
    "organizerName": "Alice",
    "isPasscodeProtected": false,
    "timezone": "Europe/Paris"
}

HTTP 201
[Captures]
publicId: jsonpath "$.publicId"

# The caller's events (organizer of one)
GET {{baseUrl}}/events
Authorization: Guest {{organizerToken}}

HTTP 200
[Asserts]
jsonpath "$.events" count == 1
jsonpath "$.events[0].isOrganizer" == true

# Get event by public id (new events default to a 09:00-21:00 day window, anchored to the creator timezone)
GET {{baseUrl}}/events/{{publicId}}

HTTP 200
[Asserts]
jsonpath "$.dayStartHour" == 9
jsonpath "$.dayEndHour" == 21
jsonpath "$.timezone" == "Europe/Paris"

# Update event params (organizer only; full replace, all four fields required)
PUT {{baseUrl}}/events/{{publicId}}/params
Authorization: Guest {{organizerToken}}
{
    "timezone": "Europe/Berlin",
    "intervalMinutes": 15,
    "dayStartHour": 9,
    "dayEndHour": 17
}

HTTP 200
[Asserts]
jsonpath "$.intervalMinutes" == 15
jsonpath "$.timezone" == "Europe/Berlin"
jsonpath "$.dayStartHour" == 9
jsonpath "$.dayEndHour" == 17

# Update event params with an inverted day window (400 invalid_day_window)
PUT {{baseUrl}}/events/{{publicId}}/params
Authorization: Guest {{organizerToken}}
{
    "timezone": "Europe/Berlin",
    "intervalMinutes": 15,
    "dayStartHour": 17,
    "dayEndHour": 9
}

HTTP 400
[Asserts]
jsonpath "$.error" == "invalid_day_window"

# Join event
POST {{baseUrl}}/events/{{publicId}}/join
Authorization: Guest {{participantToken}}
{
    "passcode": "ABC234",
    "participantName": "Bob",
    "timezone": "America/New_York"
}

HTTP 201
[Captures]
participantId: jsonpath "$.participantId"

# Join event with an optional PIN (4 to 8 digits), to get back in from another device
POST {{baseUrl}}/events/{{publicId}}/join
Authorization: Guest {{pinParticipantToken}}
{
    "participantName": "Carol",
    "timezone": "Europe/Paris",
    "pin": "4821"
}

HTTP 201
[Captures]
pinParticipantId: jsonpath "$.participantId"

# A PIN that is not 4 to 8 digits is rejected
POST {{baseUrl}}/events/{{publicId}}/join
Authorization: Guest {{secondDeviceToken}}
{
    "participantName": "Dan",
    "timezone": "Europe/Paris",
    "pin": "12ab"
}

HTTP 400

# List the event's participants (any guest, joined or not; X-Event-Passcode header for protected events)
GET {{baseUrl}}/events/{{publicId}}/participants
Authorization: Guest {{secondDeviceToken}}

HTTP 200
[Asserts]
jsonpath "$.participants" count == 3
jsonpath "$.participants[0].name" == "Alice"
jsonpath "$.participants[0].isOrganizer" == true
jsonpath "$.participants[1].name" == "Bob"
jsonpath "$.participants[1].hasPin" == false
jsonpath "$.participants[2].name" == "Carol"
jsonpath "$.participants[2].hasPin" == true
jsonpath "$.participants[2].participantId" == "{{pinParticipantId}}"

# Claim with a wrong PIN (counts one failed attempt; 5 in a row lock the participant -> 429 pin_locked)
POST {{baseUrl}}/events/{{publicId}}/participants/{{pinParticipantId}}/claim
Authorization: Guest {{secondDeviceToken}}
{
    "pin": "0000"
}

HTTP 401
[Asserts]
jsonpath "$.error" == "invalid_pin"

# A participant without a PIN cannot be claimed
POST {{baseUrl}}/events/{{publicId}}/participants/{{participantId}}/claim
Authorization: Guest {{secondDeviceToken}}
{
    "pin": "0000"
}

HTTP 409
[Asserts]
jsonpath "$.error" == "pin_not_set"

# Claim with the right PIN: the second device now acts as Carol, alongside her first device
POST {{baseUrl}}/events/{{publicId}}/participants/{{pinParticipantId}}/claim
Authorization: Guest {{secondDeviceToken}}
{
    "pin": "4821"
}

HTTP 200
[Asserts]
jsonpath "$.participantId" == "{{pinParticipantId}}"
jsonpath "$.name" == "Carol"

# The second device resolves to the claimed participant
GET {{baseUrl}}/events/{{publicId}}/participant
Authorization: Guest {{secondDeviceToken}}

HTTP 200
[Asserts]
jsonpath "$.participantId" == "{{pinParticipantId}}"

# A participant cannot change the event's params
PUT {{baseUrl}}/events/{{publicId}}/params
Authorization: Guest {{participantToken}}
{
    "timezone": "Europe/Berlin",
    "intervalMinutes": 30,
    "dayStartHour": 9,
    "dayEndHour": 17
}

HTTP 403
[Asserts]
jsonpath "$.error" == "forbidden"

# A participant cannot delete the event
DELETE {{baseUrl}}/events/{{publicId}}
Authorization: Guest {{participantToken}}

HTTP 403
[Asserts]
jsonpath "$.error" == "forbidden"

# Leave event (no body; the caller is the token's guest)
POST {{baseUrl}}/events/{{publicId}}/leave
Authorization: Guest {{participantToken}}

HTTP 204

# Delete without a token
DELETE {{baseUrl}}/events/{{publicId}}

HTTP 401
[Asserts]
jsonpath "$.error" == "unauthorized"

# Delete the event (organizer only)
DELETE {{baseUrl}}/events/{{publicId}}
Authorization: Guest {{organizerToken}}

HTTP 204

# Assert the event is gone
GET {{baseUrl}}/events/{{publicId}}

HTTP 404
