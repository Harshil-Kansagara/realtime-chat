# Architecture

## Layers

Dependencies point inwards. `Application` defines what it needs as interfaces (`Ports.cs`), and the
outer projects provide them.

| Project | Knows about | Provides |
|---|---|---|
| `Domain` | Nothing | `Guest`, `Room`, `Message` and their validation |
| `Application` | `Domain` | `MatchmakingService`, `ConversationService` |
| `Infrastructure` | `Application` | `EfChatStore`, `RedisWaitingGuests`, `RedisPresence` |
| `Api` | All of the above | Endpoints, `ChatHub`, tokens, `PresenceWorker` |

## Finding a partner

```mermaid
sequenceDiagram
    participant A as Asha (server 1)
    participant R as Redis
    participant P as PostgreSQL
    participant B as Ravi (server 2)
    A->>R: match script
    R-->>A: nobody yet, Asha is waiting
    B->>R: match script
    R-->>B: Asha, removed from the queue
    B->>P: insert room
    P-->>B: saved
    B-->>A: Matched, through the Redis backplane
```

The script looks through each of the guest's interests in turn, then at everyone waiting, and takes the
person who has waited longest. It skips anyone who is no longer online.

If saving the room fails, the partner goes back in the queue instead of being lost.

## Sending a message

1. The browser shows the message at once and sends it with an ID it generated.
2. The server finds the sender's open room from their token. The browser never names a room.
3. PostgreSQL stores it. A unique index on room, sender and message ID turns a retry into a lookup.
4. Both guests receive it, on every tab they have open, whichever server they use.

## Noticing that someone has gone

Every five seconds each server records its connected guests in a Redis sorted set, scored by time. Each
server also looks for guests whose time is more than 20 seconds old and ends their chats.

Nothing special happens when a connection drops, so a refresh, a lost signal and a crashed server all
follow the same path. Two servers may notice the same guest; only the one whose `UPDATE` changes the
room sends the notification.

## Data

```mermaid
erDiagram
    guests ||--o{ room_members : joins
    rooms ||--|{ room_members : has
    room_members ||--o{ messages : sends
    guests {
        uuid Id PK
        varchar DisplayName
        text_array Interests
    }
    rooms {
        uuid Id PK
        timestamptz StartedAt
        timestamptz EndedAt
        int EndReason
    }
    room_members {
        uuid RoomId PK
        uuid GuestId PK
        timestamptz LeftAt
    }
    messages {
        bigint Id PK
        uuid RoomId FK
        uuid SenderId FK
        uuid ClientMessageId
        varchar Text
        timestamptz SentAt
    }
```
