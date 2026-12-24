import { Injectable } from '@angular/core';
import {
  HttpTransportType,
  HubConnection,
  HubConnectionBuilder,
  HubConnectionState,
  LogLevel,
} from '@microsoft/signalr';
import { GuestSession, Message, Room, RoomEndReason } from './chat.models';

export interface ChatEvents {
  matched(room: Room): void;
  messageReceived(message: Message): void;
  partnerTyping(roomId: string): void;
  roomEnded(roomId: string, reason: RoomEndReason): void;
  reconnecting(): void;
  reconnected(): void;
}

/** The only place that talks to the server. */
@Injectable({ providedIn: 'root' })
export class ChatConnection {
  private hub: HubConnection | null = null;
  private token = '';

  async createGuest(displayName: string, interests: string[]): Promise<GuestSession> {
    const response = await fetch('/api/v1/guests', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ displayName, interests }),
    });
    if (response.status === 429) {
      throw new Error('Too many new chats from this network. Try again in a minute.');
    }
    if (!response.ok) {
      const problem = await response.json().catch(() => null);
      throw new Error(problem?.detail ?? 'Could not reach the server. Try again.');
    }
    return response.json();
  }

  async open(session: GuestSession, events: ChatEvents): Promise<void> {
    await this.close();
    this.token = session.accessToken;
    const hub = new HubConnectionBuilder()
      .withUrl('/hubs/chat', {
        accessTokenFactory: () => this.token,
        // One WebSocket and no negotiate request, so the load balancer needs no sticky sessions.
        skipNegotiation: true,
        transport: HttpTransportType.WebSockets,
      })
      .withAutomaticReconnect({
        // Keeps trying: the default policy gives up after about 40 seconds.
        nextRetryDelayInMilliseconds: (retry) =>
          Math.min(1000 * 2 ** retry.previousRetryCount, 10_000),
      })
      .configureLogging(LogLevel.Warning)
      .build();
    hub.on('Matched', events.matched);
    hub.on('MessageReceived', events.messageReceived);
    hub.on('PartnerTyping', events.partnerTyping);
    hub.on('RoomEnded', events.roomEnded);
    hub.onreconnecting(events.reconnecting);
    hub.onreconnected(events.reconnected);
    this.hub = hub;
    await hub.start();
  }

  async close(): Promise<void> {
    const hub = this.hub;
    this.hub = null;
    await hub?.stop();
  }

  async joinQueue(): Promise<Room | null> {
    return (await this.call<{ room: Room | null }>('JoinQueue')).room;
  }

  leaveQueue = () => this.call<void>('LeaveQueue');
  activeRoom = () => this.call<Room | null>('GetActiveRoom');
  leaveRoom = () => this.call<void>('LeaveRoom');
  send = (clientMessageId: string, text: string) =>
    this.call<Message>('SendMessage', clientMessageId, text);

  /** Only a hint, so it is dropped rather than queued when offline. */
  typing(): void {
    if (this.hub?.state === HubConnectionState.Connected) {
      this.hub.send('Typing').catch(() => undefined);
    }
  }

  /** The latest messages of a room, oldest first. */
  async history(roomId: string): Promise<Message[]> {
    const response = await fetch(`/api/v1/rooms/${roomId}/messages?limit=100`, {
      headers: { Authorization: `Bearer ${this.token}` },
    });
    if (!response.ok) {
      throw new Error('Could not load earlier messages.');
    }
    const page: { messages: Message[] } = await response.json();
    return page.messages.reverse();
  }

  private call<T>(method: string, ...args: unknown[]): Promise<T> {
    if (!this.hub) {
      return Promise.reject(new Error('Not connected.'));
    }
    return this.hub.invoke<T>(method, ...args);
  }
}
