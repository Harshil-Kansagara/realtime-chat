# Realtime Chat

[![CI](https://github.com/Harshil-Kansagara/realtime-chat/actions/workflows/ci.yml/badge.svg)](https://github.com/Harshil-Kansagara/realtime-chat/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

Anonymous one-to-one chat that pairs people by shared interests. Built with .NET 10, SignalR,
PostgreSQL, Redis and Angular, and designed to run on several servers at once.

![Two guests chatting about music and travel](docs/images/chat.png)

| Choose interests | On a phone |
|---|---|
| <img src="docs/images/start.png" alt="Start screen with a name and interests" width="560"> | <img src="docs/images/chat-mobile.png" alt="The same chat on a phone" width="200"> |

## What it does

- **Pairs two people** by a shared interest, or with whoever has waited longest if nobody shares one.
- **Never double-books anyone.** Matching is a single atomic step in Redis, and the database allows
  each guest one open chat.
- **Survives bad connections.** A guest has 20 seconds to reconnect before the chat ends, missed
  messages are loaded on return, and a retried message is stored only once.
- **Runs on several servers.** Two people can chat while connected to different ones, with no sticky
  sessions. If a server crashes, the others clean up after it.
- **Trusts only the token.** The sender comes from a signed token, never from what the browser says.

## How it works

```mermaid
flowchart LR
    A[Browser · Angular] <-->|WebSocket| LB[nginx]
    B[Browser · Angular] <-->|WebSocket| LB
    LB <--> S1[API server 1<br/>ASP.NET Core + SignalR]
    LB <--> S2[API server 2<br/>ASP.NET Core + SignalR]
    S1 & S2 <-->|waiting guests, presence,<br/>messages between servers| R[(Redis)]
    S1 & S2 -->|guests, rooms, messages| P[(PostgreSQL)]
```

| Layer | Technology |
|---|---|
| API | .NET 10, ASP.NET Core minimal APIs, SignalR, JWT |
| Data | PostgreSQL with EF Core, Redis with Lua scripts |
| Web | Angular 22, TypeScript, signals |
| Tests | xUnit v3 against real PostgreSQL and Redis, Vitest |
| Delivery | Docker, nginx, GitHub Actions |

More detail: [architecture](docs/architecture.md) · [design decisions](docs/decisions.md)

## Run it

With Docker:

```bash
docker compose up --build
```

Open <http://localhost:8080> in two browser tabs. Each tab is a separate guest, so you can chat with
yourself. This starts two API servers behind nginx.

For development you need the .NET 10 SDK and Node 22:

```bash
docker compose up -d postgres redis
dotnet run --project src/RealtimeChat.Api      # http://localhost:5080

cd web
npm ci
npm start                                      # http://localhost:4200
```

## Tests

```bash
docker compose up -d postgres redis
dotnet test
cd web && npm test -- --watch=false
```

The integration tests start two complete servers that share one database and one Redis. They check,
among other things, that:

- guests on different servers can chat
- 40 guests joining at the same moment form exactly 20 rooms
- a short disconnect keeps the chat and a long one ends it
- a retried message is stored and delivered once
- a stranger cannot read a room, and a forged token is refused

They use Redis database 15 and clear it before each test.

## Project structure

```
src/
  RealtimeChat.Domain          Guests, rooms, messages and their rules
  RealtimeChat.Application     Matching and conversations, with no framework code
  RealtimeChat.Infrastructure  EF Core, Redis scripts, health checks
  RealtimeChat.Api             Endpoints, SignalR hub, authentication
tests/                         Unit and two-server integration tests
web/                           Angular app
```

## API

| | Purpose |
|---|---|
| `POST /api/v1/guests` | Start an anonymous session and get a token |
| `GET /api/v1/rooms/{roomId}/messages` | Read a room you were in, newest first |
| `/hubs/chat` | SignalR hub: `JoinQueue`, `LeaveQueue`, `SendMessage`, `Typing`, `LeaveRoom`, `GetActiveRoom` |
| `GET /health/live`, `/health/ready` | Process is up; PostgreSQL and Redis respond |

In development the OpenAPI document is at `/openapi/v1.json`.

## Configuration

| Setting | Purpose | Default |
|---|---|---|
| `ConnectionStrings__Postgres`, `ConnectionStrings__Redis` | Required | |
| `Jwt__Key` | Signing key, at least 32 characters. Required | |
| `Presence__GraceSeconds` | How long a guest can be disconnected | 20 |
| `Presence__HeartbeatSeconds` | How often servers report who is connected | 5 |
| `RateLimits__GuestsPerMinute` | New sessions per address, per server | 10 |
| `Database__MigrateOnStartup` | Apply migrations when the API starts | `false` |

The sample key in `appsettings.Development.json` is for local use only.

## Limitations

- There is no reporting, blocking or moderation. A public launch would need all three.
- Messages are kept until deleted from the database, and are not end-to-end encrypted.
- Rate limits are counted per server.
- Text only: no images or files.

## License

[MIT](LICENSE)
