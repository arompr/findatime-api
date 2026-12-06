SELECT p.id AS participant_id,
       p.name,
       (e.organizer_participant_id = p.id) AS is_organizer,
       (p.pin_hash IS NOT NULL) AS has_pin
FROM participants p
JOIN events e ON e.id = p.event_id
WHERE e.public_id = @publicId
ORDER BY p.name, p.id
