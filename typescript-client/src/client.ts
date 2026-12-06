import {
  claimParticipant,
  createEvent,
  createGuest,
  deleteEvent,
  getEvent,
  getEventAvailabilities,
  getMyParticipant,
  getParticipantAvailability,
  health,
  joinEvent,
  leaveEvent,
  listEventParticipants,
  searchEvents,
  setAvailability,
  updateEventParams,
} from "./generated/sdk.gen";

export { client } from "./generated/client.gen";

export const FindAtimeApi = {
  createGuest,
  createEvent,
  searchEvents,
  getEvent,
  updateEventParams,
  deleteEvent,
  joinEvent,
  leaveEvent,
  listEventParticipants,
  claimParticipant,
  getMyParticipant,
  setAvailability,
  getEventAvailabilities,
  getParticipantAvailability,
  health,
};

type Assert<T extends true> = T;

type AllGeneratedOperationsExposed = Assert<
  Exclude<
    keyof typeof import("./generated/sdk.gen"),
    keyof typeof FindAtimeApi
  > extends never
    ? true
    : false
>;
