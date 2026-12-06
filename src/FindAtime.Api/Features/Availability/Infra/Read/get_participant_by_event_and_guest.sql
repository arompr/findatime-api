SELECT p.id AS participant_id, p.name
FROM participants p
JOIN events e ON e.id = p.event_id
WHERE e.public_id = @publicId
  AND (p.guest_id = @guestId
       OR EXISTS (SELECT 1 FROM participant_guests pg
                  WHERE pg.participant_id = p.id AND pg.guest_id = @guestId))
