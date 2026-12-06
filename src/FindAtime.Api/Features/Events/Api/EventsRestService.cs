using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;

public static class EventsRestService
{
    public const string JoinRateLimitPolicy = "join";

    public static void MapEvents(this WebApplication app)
    {
        app.MapPost(
                "/events",
                async (CreateEventRequestParams requestParams, ClaimsPrincipal user, CreateEvent createEvent) =>
                {
                    if (string.IsNullOrWhiteSpace(requestParams.OrganizerName))
                        return Results.BadRequest("organizerName is required");

                    if (requestParams.OrganizerPin is not null && !ParticipantPinPolicy.IsValidFormat(requestParams.OrganizerPin))
                        return Results.BadRequest("organizerPin must be 4 to 8 digits");

                    var response = await createEvent.Execute(
                        requestParams.Name,
                        user.GetGuestId().ToString(),
                        requestParams.OrganizerName,
                        requestParams.IsPasscodeProtected,
                        string.IsNullOrWhiteSpace(requestParams.Timezone) ? null : requestParams.Timezone,
                        requestParams.OrganizerPin
                    );
                    return Results.Created($"/events/{response.PublicId}", response);
                }
            )
            .WithName("CreateEvent")
            .RequireAuthorization()
            .Produces<CreateEventResponse>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);

        app.MapGet(
                "/events",
                async (ClaimsPrincipal user, ReadEventService readEventService) =>
                {
                    IReadOnlyList<EventSummaryDto> events = await readEventService.SearchEvents(user.GetGuestId());
                    var response = new SearchEventsResponse(
                        events.Select(e => new EventSummaryResponse(e.PublicId, e.Name, e.IsOrganizer)).ToList()
                    );
                    return Results.Ok(response);
                }
            )
            .WithName("SearchEvents")
            .RequireAuthorization()
            .Produces<SearchEventsResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized);

        app.MapGet(
                "/events/{publicId}",
                async (string publicId, ReadEventService readEventService) =>
                {
                    EventDto? dto = await readEventService.GetEventByPublicId(publicId);
                    if (dto is null)
                        throw new EventNotFoundException(publicId);

                    GetEventResponse response = new(
                        dto.PublicId,
                        dto.Name,
                        dto.IsPasscodeProtected,
                        dto.Timezone,
                        dto.IntervalMinutes,
                        dto.DayStartHour,
                        dto.DayEndHour
                    );
                    return Results.Ok(response);
                }
            )
            .WithName("GetEvent")
            .Produces<GetEventResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);

        app.MapPut(
                "/events/{publicId}/params",
                async (string publicId, UpdateEventParamsRequestParams requestParams, ClaimsPrincipal user, UpdateEventParams updateEventParams) =>
                {
                    if (requestParams.IntervalMinutes is null)
                        return Results.BadRequest("intervalMinutes is required");

                    if (requestParams.DayStartHour is null)
                        return Results.BadRequest("dayStartHour is required");

                    if (requestParams.DayEndHour is null)
                        return Results.BadRequest("dayEndHour is required");

                    UpdateEventParamsResponse response = await updateEventParams.Execute(
                        publicId,
                        user.GetGuestId(),
                        requestParams.Timezone,
                        requestParams.IntervalMinutes.Value,
                        requestParams.DayStartHour.Value,
                        requestParams.DayEndHour.Value
                    );

                    return Results.Ok(response);
                }
            )
            .WithName("UpdateEventParams")
            .RequireAuthorization()
            .Produces<UpdateEventParamsResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        app.MapPost(
                "/events/{publicId}/join",
                async (string publicId, JoinEventRequestParams requestParams, ClaimsPrincipal user, JoinEvent joinEvent) =>
                {
                    if (string.IsNullOrWhiteSpace(requestParams.ParticipantName))
                        return Results.BadRequest("participantName is required");

                    if (string.IsNullOrWhiteSpace(requestParams.Timezone))
                        return Results.BadRequest("timezone is required");

                    if (requestParams.Pin is not null && !ParticipantPinPolicy.IsValidFormat(requestParams.Pin))
                        return Results.BadRequest("pin must be 4 to 8 digits");

                    JoinEventResponse response = await joinEvent.Execute(
                        publicId,
                        requestParams.Passcode,
                        user.GetGuestId().ToString(),
                        requestParams.ParticipantName,
                        requestParams.Timezone,
                        requestParams.Pin
                    );

                    return Results.Created($"/events/{publicId}/participants/{response.ParticipantId}", response);
                }
            )
            .WithName("JoinEvent")
            .RequireAuthorization()
            .RequireRateLimiting(JoinRateLimitPolicy)
            .Produces<JoinEventResponse>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status429TooManyRequests);

        app.MapGet(
                "/events/{publicId}/participants",
                async (
                    string publicId,
                    [FromHeader(Name = "X-Event-Passcode")] string? passcode,
                    ListEventParticipants listEventParticipants) =>
                {
                    IReadOnlyList<EventParticipantDto> participants = await listEventParticipants.Execute(publicId, passcode);

                    return Results.Ok(new ListEventParticipantsResponse(
                        participants
                            .Select(p => new EventParticipantResponse(p.ParticipantId, p.Name, p.IsOrganizer, p.HasPin))
                            .ToList()
                    ));
                }
            )
            .WithName("ListEventParticipants")
            .RequireAuthorization()
            .Produces<ListEventParticipantsResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);

        app.MapPost(
                "/events/{publicId}/participants/{participantId}/claim",
                async (
                    string publicId,
                    string participantId,
                    ClaimParticipantRequestParams requestParams,
                    ClaimsPrincipal user,
                    ClaimParticipant claimParticipant) =>
                {
                    if (!Guid.TryParse(participantId, out var parsedParticipantId))
                        return Results.BadRequest("participantId must be a valid uuid");

                    if (!ParticipantPinPolicy.IsValidFormat(requestParams.Pin))
                        return Results.BadRequest("pin must be 4 to 8 digits");

                    ClaimParticipantResponse response = await claimParticipant.Execute(
                        publicId,
                        parsedParticipantId,
                        user.GetGuestId(),
                        requestParams.Pin,
                        requestParams.Passcode
                    );

                    return Results.Ok(response);
                }
            )
            .WithName("ClaimParticipant")
            .RequireAuthorization()
            .RequireRateLimiting(JoinRateLimitPolicy)
            .WithTransaction(commitOn: typeof(InvalidPinException))
            .Produces<ClaimParticipantResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status429TooManyRequests);

        app.MapPost(
                "/events/{publicId}/leave",
                async (string publicId, ClaimsPrincipal user, LeaveEvent leaveEvent) =>
                {
                    await leaveEvent.Execute(publicId, user.GetGuestId().ToString());

                    return Results.NoContent();
                }
            )
            .WithName("LeaveEvent")
            .RequireAuthorization()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status409Conflict);

        app.MapDelete(
                "/events/{publicId}",
                async (string publicId, ClaimsPrincipal user, DeleteEvent deleteEvent) =>
                {
                    await deleteEvent.Execute(publicId, user.GetGuestId());

                    return Results.NoContent();
                }
            )
            .WithName("DeleteEvent")
            .RequireAuthorization()
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound);
    }
}
