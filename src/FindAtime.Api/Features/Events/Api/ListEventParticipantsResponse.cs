public record ListEventParticipantsResponse(IReadOnlyList<EventParticipantResponse> Participants);

public record EventParticipantResponse(string ParticipantId, string Name, bool IsOrganizer, bool HasPin);
