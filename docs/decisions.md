# Design decisions

## Match in a Redis script, not in application code

Reading the queue and then removing someone from it takes two steps, and another server can act in
between. A Lua script runs as one step, so no lock is needed. PostgreSQL adds a second guarantee: a
unique index over open memberships allows one open room per guest, even if the queue is wrong.

**Cost:** some logic lives in Lua, and all queue keys sit on one Redis node.

## Keep presence as "last seen", not "connected" and "disconnected"

Disconnect events are lost when a server crashes. A timestamp that stops moving is not.

**Cost:** the other person learns about a dropped connection up to about 25 seconds later.

## Use WebSockets only

SignalR normally negotiates first, and both requests must reach the same server. Skipping that step
removes the need for sticky sessions.

**Cost:** networks that block WebSockets cannot use the app.

## PostgreSQL for messages

Rooms and memberships need transactions and unique constraints, and the message volume here is modest.
Messages could move to a store built for heavy writes later, behind `IChatStore`.

## Anonymous guests with signed tokens

A guest is a row and a 12-hour token. There are no passwords or email addresses to protect.

**Cost:** clearing the browser's data loses the identity, and one token cannot be revoked early.
