public record CreateEventRequestParams(string Name, string OrganizerName, bool IsPasscodeProtected, string? Timezone = null, string? OrganizerPin = null);
