import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ChatConnection, ChatEvents } from './chat-connection';
import { ChatStore, readable } from './chat-store';
import { GuestSession, Message, Room, RoomEndReason } from './chat.models';

const session: GuestSession = {
  guestId: 'me',
  displayName: 'Asha',
  interests: [],
  accessToken: 't',
};
const room: Room = { id: 'r1', partnerName: 'Ravi', sharedInterests: ['music'], startedAt: '' };
const message = (id: number, text: string, change: Partial<Message> = {}): Message => ({
  id,
  roomId: 'r1',
  senderId: 'them',
  clientMessageId: `c${id}`,
  text,
  sentAt: '2026-01-01T10:00:00Z',
  ...change,
});

describe('ChatStore', () => {
  let events: ChatEvents;
  let store: ChatStore;
  const connection = {
    createGuest: vi.fn(),
    open: vi.fn(),
    joinQueue: vi.fn(),
    activeRoom: vi.fn(),
    history: vi.fn(),
    send: vi.fn(),
    typing: vi.fn(),
  };
  const texts = () => store.lines().map((l) => l.text);

  beforeEach(async () => {
    vi.resetAllMocks();
    sessionStorage.clear();
    connection.createGuest.mockResolvedValue(session);
    connection.open.mockImplementation(async (_: GuestSession, e: ChatEvents) => void (events = e));
    connection.joinQueue.mockResolvedValue(room);
    connection.history.mockResolvedValue([]);
    TestBed.configureTestingModule({
      providers: [{ provide: ChatConnection, useValue: connection }],
    });
    store = TestBed.inject(ChatStore);
    await store.start('Asha', []);
  });

  it('opens the chat once when the match arrives as a reply and an event', () => {
    events.messageReceived(message(1, 'Hi'));
    events.matched(room);

    expect(store.screen()).toBe('chat');
    expect(texts()).toEqual(['Hi']);
  });

  it('keeps messages in server order and ignores repeats and other rooms', () => {
    events.messageReceived(message(2, 'second'));
    events.messageReceived(message(1, 'first'));
    events.messageReceived(message(2, 'second'));
    events.messageReceived(message(3, 'elsewhere', { roomId: 'r2' }));

    expect(texts()).toEqual(['first', 'second']);
  });

  it('retries a failed message under the same ID', async () => {
    connection.send.mockRejectedValueOnce(new Error('Not connected.'));
    await store.send('Hello');
    const [failed] = store.lines();
    expect(failed.failed).toBe(true);

    connection.send.mockImplementationOnce(async (id: string, text: string) =>
      message(5, text, { senderId: 'me', clientMessageId: id }),
    );
    await store.retry(failed);

    expect(connection.send.mock.calls[1][0]).toBe(connection.send.mock.calls[0][0]);
    expect(store.lines()).toEqual([expect.objectContaining({ id: 5, failed: false, mine: true })]);
  });

  it('loads what was missed after a reconnect', async () => {
    connection.activeRoom.mockResolvedValue(room);
    connection.history.mockResolvedValue([message(1, 'sent while you were away')]);

    events.reconnecting();
    expect(store.canSend()).toBe(false);
    events.reconnected();

    await vi.waitFor(() => expect(texts()).toEqual(['sent while you were away']));
    expect(store.canSend()).toBe(true);
  });

  it('stops sending once the chat ends', () => {
    events.roomEnded('r1', RoomEndReason.Left);

    expect(store.canSend()).toBe(false);
  });

  it('shows only the part of a server error meant for people', () => {
    const error = new Error(
      "An unexpected error occurred invoking 'SendMessage' on the server. HubException: This chat has ended.",
    );
    expect(readable(error)).toBe('This chat has ended.');
  });
});
