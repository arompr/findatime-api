using Dapper;

public class ReadEventService
{
    private static readonly string GetEventByPublicIdSql = Sql.Load("get_event_by_public_id.sql");
    private static readonly string SearchEventsSql = Sql.Load("search_events.sql");
    private static readonly string GetEventParticipantsSql = Sql.Load("get_event_participants.sql");

    private IReadConnectionProvider _connectionProvider;

    public ReadEventService(IReadConnectionProvider connectionProvider)
    {
        _connectionProvider = connectionProvider;
    }

    public async Task<EventDto?> GetEventByPublicId(string publicId)
    {
        var connection = await _connectionProvider.OpenAsync();

        await using var reader = await connection.ExecuteReaderAsync(GetEventByPublicIdSql, new { publicId });

        if (!await reader.ReadAsync())
            return null;

        var timezoneOrdinal = reader.GetOrdinal("timezone");
        string? timezone = reader.IsDBNull(timezoneOrdinal)
            ? null
            : reader.GetString(timezoneOrdinal);

        return new EventDto(
            reader.GetString(reader.GetOrdinal("public_id")),
            reader.GetString(reader.GetOrdinal("name")),
            timezone,
            reader.GetInt32(reader.GetOrdinal("interval_minutes")),
            reader.GetInt32(reader.GetOrdinal("day_start_hour")),
            reader.GetInt32(reader.GetOrdinal("day_end_hour")),
            reader.GetBoolean(reader.GetOrdinal("is_passcode_protected"))
        );
    }

    public async Task<IReadOnlyList<EventSummaryDto>> SearchEvents(Guid guestId)
    {
        var connection = await _connectionProvider.OpenAsync();

        await using var reader = await connection.ExecuteReaderAsync(SearchEventsSql, new { guestId });

        var results = new List<EventSummaryDto>();
        while (await reader.ReadAsync())
        {
            results.Add(new EventSummaryDto(
                reader.GetString(reader.GetOrdinal("public_id")),
                reader.GetString(reader.GetOrdinal("name")),
                reader.GetBoolean(reader.GetOrdinal("is_organizer"))
            ));
        }

        return results;
    }

    public async Task<IReadOnlyList<EventParticipantDto>> GetParticipants(string publicId)
    {
        var connection = await _connectionProvider.OpenAsync();

        await using var reader = await connection.ExecuteReaderAsync(GetEventParticipantsSql, new { publicId });

        var results = new List<EventParticipantDto>();
        while (await reader.ReadAsync())
        {
            results.Add(new EventParticipantDto(
                reader.GetGuid(reader.GetOrdinal("participant_id")).ToString(),
                reader.GetString(reader.GetOrdinal("name")),
                reader.GetBoolean(reader.GetOrdinal("is_organizer")),
                reader.GetBoolean(reader.GetOrdinal("has_pin"))
            ));
        }

        return results;
    }
}
