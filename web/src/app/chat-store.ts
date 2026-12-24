import { Injectable, computed, inject, signal } from '@angular/core';
import { ChatConnection, ChatEvents } from './chat-connection';
import { ChatLine, GuestSession, Message, Room, RoomEndReason } from './chat.models';

export type Screen = 'start' | 'waiting' | 'chat';

const SESSION_KEY = 'common-ground.session';
const TYPING_INTERVAL_MS = 2000;
const TYPING_VISIBLE_MS = 3500;

/** Everything on screen, and the rules for changing it. */
@Injectable({ providedIn: 'root' })
export class ChatStore {
  private readonly connection = inject(ChatConnection);

  readonly screen = signal<Screen>('start');
  readonly room = signal<Room | null>(null);
  readonly lines = signal<ChatLine[]>([]);
  readonly endedBecause = signal<string | null>(null);
  readonly online = signal(true);
  readonly busy = signal(false);
  readonly partnerTyping = signal(false);
  readonly error = signal<string | null>(null);
  readonly canSend = computed(() => this.online() && !this.endedBecause());

  private session: GuestSession | null = null;
  private lastTypingSentAt = 0;
  private typingTimer?: ReturnType<typeof setTimeout>;

  private readonly events: ChatEvents = {
    matched: (room) => void this.enter(room),
    messageReceived: (message) => this.receive(message),
    partnerTyping: (roomId) => this.showTyping(roomId),
    roomEnded: (roomId, reason) => this.end(roomId, reason),
    reconnecting: () => this.online.set(false),
    reconnected: () => void this.run(() => this.resume()),
  };

  /** After a page refresh, goes back to the open chat if there is one. */
  async restore(): Promise<void> {
    const saved = readSession();
    if (!saved) {
      return;
    }
    try {
      await this.connection.open(saved, this.events);
      this.session = saved;
      const room = await this.connection.activeRoom();
      if (room) {
        await this.enter(room);
      }
    } catch {
      saveSession(null);
      this.session = null;
    }
  }

  start(displayName: string, interests: string[]): Promise<void> {
    return this.run(async () => {
      const session = await this.connection.createGuest(displayName, interests);
      await this.connection.open(session, this.events);
      this.session = session;
      saveSession(session);
      await this.findPartner();
    });
  }

  next(): Promise<void> {
    return this.run(() => this.findPartner());
  }

  cancelWaiting(): Promise<void> {
    return this.run(async () => {
      await this.connection.leaveQueue();
      // A match can land just before the queue is left. Keep it if so.
      if (this.screen() === 'waiting') {
        this.screen.set('start');
      }
    });
  }

  leave(): Promise<void> {
    return this.run(() => this.connection.leaveRoom());
  }

  goHome(): void {
    this.room.set(null);
    this.lines.set([]);
    this.screen.set('start');
  }

  async send(text: string): Promise<void> {
    const line: ChatLine = {
      clientMessageId: crypto.randomUUID(),
      mine: true,
      text,
      sentAt: new Date().toISOString(),
      id: null,
      failed: false,
    };
    this.lines.update((lines) => [...lines, line]);
    this.lastTypingSentAt = 0; // The next message shows as typing straight away.
    await this.deliver(line);
  }

  /** Uses the same message ID, so the server never stores a retry twice. */
  retry(line: ChatLine): Promise<void> {
    this.patch(line.clientMessageId, { failed: false });
    return this.deliver(line);
  }

  notifyTyping(): void {
    if (Date.now() - this.lastTypingSentAt > TYPING_INTERVAL_MS) {
      this.lastTypingSentAt = Date.now();
      this.connection.typing();
    }
  }

  private async deliver(line: ChatLine): Promise<void> {
    try {
      this.receive(await this.connection.send(line.clientMessageId, line.text));
    } catch (error) {
      this.patch(line.clientMessageId, { failed: true });
      this.error.set(readable(error));
    }
  }

  private async findPartner(): Promise<void> {
    this.room.set(null);
    this.lines.set([]);
    this.endedBecause.set(null);
    this.screen.set('waiting');
    const room = await this.connection.joinQueue();
    if (room) {
      await this.enter(room);
    }
  }

  /** Puts the screen back in step with the server after a dropped connection. */
  private async resume(): Promise<void> {
    this.online.set(true);
    if (this.screen() === 'waiting') {
      await this.findPartner();
      return;
    }
    const room = this.room();
    if (!room || this.endedBecause()) {
      return;
    }
    const active = await this.connection.activeRoom();
    if (active?.id === room.id) {
      await this.loadHistory(room.id);
    } else {
      this.end(room.id, RoomEndReason.Disconnected);
    }
  }

  private async enter(room: Room): Promise<void> {
    // The match arrives twice for the guest who completed it: as a reply and as an event.
    if (this.room()?.id === room.id) {
      return;
    }
    this.room.set(room);
    this.lines.set([]);
    this.endedBecause.set(null);
    this.partnerTyping.set(false);
    this.screen.set('chat');
    await this.run(() => this.loadHistory(room.id));
  }

  private async loadHistory(roomId: string): Promise<void> {
    (await this.connection.history(roomId)).forEach((message) => this.receive(message));
  }

  private receive(message: Message): void {
    if (message.roomId !== this.room()?.id) {
      return;
    }
    const line: ChatLine = {
      clientMessageId: message.clientMessageId,
      mine: message.senderId === this.session?.guestId,
      text: message.text,
      sentAt: message.sentAt,
      id: message.id,
      failed: false,
    };
    if (!line.mine) {
      this.partnerTyping.set(false);
    }
    this.lines.update((lines) =>
      [...lines.filter((l) => l.clientMessageId !== line.clientMessageId), line].sort(
        // Unsent lines have no server ID yet and stay at the bottom.
        (a, b) => (a.id ?? Infinity) - (b.id ?? Infinity) || 0,
      ),
    );
  }

  private showTyping(roomId: string): void {
    if (roomId !== this.room()?.id) {
      return;
    }
    this.partnerTyping.set(true);
    clearTimeout(this.typingTimer);
    this.typingTimer = setTimeout(() => this.partnerTyping.set(false), TYPING_VISIBLE_MS);
  }

  private end(roomId: string, reason: RoomEndReason): void {
    if (roomId !== this.room()?.id) {
      return;
    }
    this.partnerTyping.set(false);
    this.endedBecause.set(
      reason === RoomEndReason.Left
        ? 'This chat has ended.'
        : 'The connection was lost, so this chat has ended.',
    );
  }

  private patch(clientMessageId: string, change: Partial<ChatLine>): void {
    this.lines.update((lines) =>
      lines.map((l) => (l.clientMessageId === clientMessageId ? { ...l, ...change } : l)),
    );
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await action();
    } catch (error) {
      this.error.set(readable(error));
      if (this.screen() === 'waiting') {
        this.screen.set('start');
      }
    } finally {
      this.busy.set(false);
    }
  }
}

/** SignalR wraps the server's message in its own text; keep only the part written for people. */
export function readable(error: unknown): string {
  const text = error instanceof Error ? error.message : '';
  const fromHub = text.split('HubException: ')[1];
  if (fromHub) {
    return fromHub;
  }
  return !text || text.includes('invo') || text.includes('fetch')
    ? 'Something went wrong. Check your connection and try again.'
    : text;
}

/** sessionStorage keeps each tab a separate guest, which also makes the app easy to try alone. */
function readSession(): GuestSession | null {
  try {
    return JSON.parse(sessionStorage.getItem(SESSION_KEY) ?? 'null');
  } catch {
    return null;
  }
}

function saveSession(session: GuestSession | null): void {
  try {
    if (session) {
      sessionStorage.setItem(SESSION_KEY, JSON.stringify(session));
    } else {
      sessionStorage.removeItem(SESSION_KEY);
    }
  } catch {
    // Storage can be blocked. The chat still works, but a refresh starts over.
  }
}
