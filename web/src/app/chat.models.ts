export interface GuestSession {
  guestId: string;
  displayName: string;
  interests: string[];
  accessToken: string;
}

export interface Room {
  id: string;
  partnerName: string;
  sharedInterests: string[];
  startedAt: string;
}

export interface Message {
  id: number;
  roomId: string;
  senderId: string;
  clientMessageId: string;
  text: string;
  sentAt: string;
}

/** A message on screen. It has no server ID until the server has stored it. */
export interface ChatLine {
  clientMessageId: string;
  mine: boolean;
  text: string;
  sentAt: string;
  id: number | null;
  failed: boolean;
}

export enum RoomEndReason {
  Left = 1,
  Disconnected = 2,
}
