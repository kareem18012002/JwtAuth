# Mafia Game API (Angular)

This guide documents the game backend added to the existing JwtAuth API. REST and SignalR require the same JWT issued by `/api/auth/login` or `/api/auth/register`.

## Base URLs and authentication

- Local API: `https://localhost:7233` (check the API launch profile if the port differs).
- Production API: `https://mafia1801.runasp.net`.
- SignalR hub: `{baseUrl}/hubs/game`.
- Send REST access tokens as `Authorization: Bearer <accessToken>`.
- SignalR sends the JWT through `accessTokenFactory`; the server accepts `access_token` from the query string only for `/hubs/game`.
- All enum values below are JSON strings: roles `Mafia`, `Citizen`, `Doctor`, `Detective`; teams `Mafia`, `Citizens`; phases `Lobby`, `Night`, `DayResults`, `DayDiscussion`, `Voting`, `Ended`.

## REST endpoints

All listed routes require authentication.

| Method | URL | Purpose |
|---|---|---|
| POST | `/api/rooms` | Create a lobby; caller is host |
| POST | `/api/rooms/join` | Join a lobby using its room code |
| POST | `/api/rooms/{code}/leave` | Leave lobby, or disconnect from an active game (grace period applies) |
| GET | `/api/rooms/{code}` | Read lobby details; only members, before game start |
| GET | `/api/games/history` | Latest 50 completed games for the current player |
| GET | `/api/players/me/stats` | Overall and per-role completed-game statistics |

### Create a room

`POST /api/rooms`

```json
{
  "maxPlayers": 8,
  "durations": {
	"nightSeconds": 45,
	"dayResultsSeconds": 10,
	"discussionSeconds": 120,
	"votingSeconds": 45
  }
}
```

All fields are optional. `maxPlayers` defaults to 12 and must be 5-12. Durations default to the `Game` configuration. Response `200`:

```json
{
  "roomCode": "A7K2PQ",
  "hostUserId": "user-id",
  "maxPlayers": 8,
  "phase": "Lobby",
  "players": [
	{ "playerId": "guid", "userId": "user-id", "isHost": true, "joinedAtUtc": "2026-11-30T08:00:00Z" }
  ]
}
```

### Join a room

`POST /api/rooms/join`

```json
{ "roomCode": "A7K2PQ" }
```

Returns the updated room response above. The room code is six uppercase letters/digits (ambiguous characters are omitted). The same user can only be in one non-ended room at a time.

### Leave a room

`POST /api/rooms/A7K2PQ/leave`, no body. Returns `204 No Content`. In a lobby the player leaves immediately and the host transfers to the earliest remaining player. During a game the player is treated as disconnected; after the configured reconnect grace period the player is eliminated and host succession is applied.

### Read a lobby

`GET /api/rooms/A7K2PQ`

Returns the room response. Only a current room member can read it, and only while phase is `Lobby`. Roles are never included in the lobby response.

### Game history

`GET /api/games/history`

Returns up to 50 most recent completed games for the caller:

```json
[
  {
	"gameId": "guid",
	"roomCode": "A7K2PQ",
	"winnerTeam": "Citizens",
	"role": "Doctor",
	"isWinner": true,
	"roundsPlayed": 3,
	"startedAtUtc": "2026-11-30T08:00:00Z",
	"endedAtUtc": "2026-11-30T08:08:00Z"
  }
]
```

### Player statistics

`GET /api/players/me/stats`

```json
{
  "gamesPlayed": 10,
  "gamesWon": 6,
  "winRate": 0.6,
  "byRole": {
	"Mafia": { "gamesPlayed": 3, "gamesWon": 2, "winRate": 0.6666666667 },
	"Citizen": { "gamesPlayed": 4, "gamesWon": 2, "winRate": 0.5 },
	"Doctor": { "gamesPlayed": 2, "gamesWon": 1, "winRate": 0.5 },
	"Detective": { "gamesPlayed": 1, "gamesWon": 1, "winRate": 1.0 }
  }
}
```

Win rates are ratios from `0` to `1`, not percentages. Roles with no games are included with zero counts and a `0` win rate.

## SignalR connection

Install `@microsoft/signalr`. Obtain a valid access token before opening the connection. The factory is called on initial connection and reconnect, so refresh the JWT there if it is near expiry. If refresh fails, clear the session and ask the player to sign in again.

```ts
import { HubConnection, HubConnectionBuilder, HubConnectionState } from '@microsoft/signalr';
import { Observable, Subject } from 'rxjs';

export class GameHubService {
  private connection?: HubConnection;
  private readonly chatSubject = new Subject<ChatMessage>();
  readonly chatMessages: Observable<ChatMessage> = this.chatSubject.asObservable();

  constructor(
	private readonly apiBaseUrl: string,
	private readonly auth: AuthSessionService // provides getValidAccessToken(), refreshing with /api/auth/refresh-token
  ) {}

  async connect(): Promise<void> {
	if (this.connection?.state === HubConnectionState.Connected) return;

	this.connection = new HubConnectionBuilder()
	  .withUrl(`${this.apiBaseUrl}/hubs/game`, {
		accessTokenFactory: () => this.auth.getValidAccessToken(),
		withCredentials: true
	  })
	  .withAutomaticReconnect()
	  .build();

	this.connection.on('ChatMessage', (message: ChatMessage) => this.chatSubject.next(message));
	this.connection.on('StateSync', state => console.log('Current game state', state));
	this.connection.on('Error', error => console.error('Game action rejected', error));
	this.connection.onreconnected(async () => {
	  // SignalR restores the connection, not its application room state. Rejoin to restore groups and receive StateSync.
	  if (this.activeRoomCode) await this.joinRoom(this.activeRoomCode);
	});

	await this.connection.start();
  }

  private activeRoomCode?: string;

  async joinRoom(roomCode: string): Promise<void> {
	await this.connection!.invoke('JoinRoom', roomCode);
	this.activeRoomCode = roomCode;
  }

  async startGame(roomCode: string): Promise<void> {
	await this.connection!.invoke('StartGame', roomCode);
  }

  async submitNightAction(roomCode: string, targetPlayerId: string): Promise<void> {
	await this.connection!.invoke('SubmitNightAction', roomCode, targetPlayerId);
  }

  async castVote(roomCode: string, targetPlayerId: string): Promise<void> {
	await this.connection!.invoke('CastVote', roomCode, targetPlayerId);
  }

  async removeVote(roomCode: string): Promise<void> {
	await this.connection!.invoke('RemoveVote', roomCode);
  }

  async sendChat(roomCode: string, text: string): Promise<void> {
	await this.connection!.invoke('SendChatMessage', roomCode, text);
  }

  async leaveRoom(roomCode: string): Promise<void> {
	await this.connection!.invoke('LeaveRoom', roomCode);
	this.activeRoomCode = undefined;
  }
}

interface ChatMessage {
  userId: string;
  fullName: string;
  text: string;
  createdAtUtc: string;
  isDeadChat: boolean;
  isMafiaChat: boolean;
}
```

`AuthSessionService.getValidAccessToken()` should use the locally stored `expiresAtUtc` to decide when to refresh. If expired or close to expiry, call `POST /api/auth/refresh-token` with `{ "refreshToken": "..." }`, save the returned `accessToken`, `refreshToken`, and `expiresAtUtc`, then return the new access token. Refresh tokens rotate and are single-use; do not retry an old refresh token. If refresh returns `401`, clear tokens and redirect to sign-in. Do not put access/refresh tokens in application logs.

## Hub client methods

Invoke methods using the exact names and positional arguments shown:

| Method | Arguments | Rules |
|---|---|---|
| `JoinRoom` | `roomCode: string` | Join the SignalR groups and receive `StateSync`; call after REST join and after reconnect |
| `LeaveRoom` | `roomCode: string` | Leave lobby immediately, or start active-game reconnect grace |
| `StartGame` | `roomCode: string` | Host only; at least five players |
| `SubmitNightAction` | `roomCode: string, targetPlayerId: string` | Living Mafia, Doctor, or Detective during Night |
| `SendChatMessage` | `roomCode: string, text: string` | Chat access depends on role, alive state, and phase |
| `CastVote` | `roomCode: string, targetPlayerId: string` | Living player during Voting; self-votes rejected; a vote can be changed |
| `RemoveVote` | `roomCode: string` | Remove the caller's current vote during Voting |

The caller's user ID is read from the validated JWT; the client cannot choose an actor/player ID. A successful `invoke` means the request was accepted by SignalR, not necessarily that the phase has advanced. Listen for server events. Rejected game actions are sent as the `Error` event and do not close the connection.

## Server events and payloads

All payloads use camelCase JSON. IDs are GUID strings; times are UTC ISO-8601 strings.

- `PlayerJoined`: `{ "playerId": "guid", "userId": "user-id", "joinedAtUtc": "..." }`
- `PlayerLeft`: `{ "userId": "user-id" }`; after reconnect timeout, also includes `"reason": "reconnect_timeout"`.
- `GameStarted` (sent privately to each player): `{ "roomCode": "A7K2PQ", "round": 1, "phase": "Night", "role": "Mafia", "team": "Mafia", "mafiaTeammateIds": ["guid"] }`. Non-Mafia get an empty teammate list.
- `StateSync` (sent only to the joining caller): `{ "roomCode": "A7K2PQ", "phase": "Night", "round": 1, "phaseEndsAtUtc": "...", "me": { "playerId": "guid", "isAlive": true, "role": "Doctor" }, "players": [{ "playerId": "guid", "isAlive": true, "role": null }], "mafiaTeammateIds": [] }`. Other living players' roles are null. Own role, Mafia teammates, configured dead-role reveals, and all roles after game end are the only exceptions.
- `PhaseChanged`: `{ "phase": "DayDiscussion", "round": 1, "phaseEndsAtUtc": "..." }`.
- `DetectiveResult` (Detective caller only): `{ "targetPlayerId": "guid", "isMafia": true }`.
- `NightResult`: `{ "eliminatedPlayerId": "guid-or-null", "revealedRole": "Citizen-or-null" }`. The role is null if role reveal is disabled or nobody died.
- `PlayerEliminated`: `{ "playerId": "guid" }`.
- `VoteUpdated`: `{ "tallies": { "target-player-guid": 3 }, "votedPlayerIds": ["voter-guid"] }`. Vote targets are not disclosed before resolution.
- `ChatMessage`: `{ "userId": "user-id", "fullName": "Player", "text": "...", "createdAtUtc": "...", "isDeadChat": false, "isMafiaChat": false }`.
- `GameEnded`: `{ "winnerTeam": "Citizens", "winningPlayerIds": ["guid"], "roles": { "player-guid": "Doctor" } }`.
- `Error`: `{ "code": "wrong_phase", "message": "This action is not allowed during DayDiscussion." }`.

General alive-player chat is delivered to the alive group during Day Discussion. Mafia chat is delivered only to living Mafia. Dead chat is delivered only to eliminated players. Chat text is limited to 500 characters by default and five messages per user per ten seconds.

## Phase sequence and game rules

1. `Lobby`: host creates the room; players join. Room size is 5-12.
2. Host invokes `StartGame`. Roles are assigned privately. Mafia count defaults to `max(1, floor(players / 4))`; from six players the default distribution also includes one Doctor and one Detective. Remaining roles are Citizens.
3. `Night`: each living Mafia submits a target; Doctor chooses a player to protect; Detective chooses a player to inspect. Night resolves as soon as all living special-role/Mafia actions are submitted, or when the night timer expires. The Mafia target needs a strict majority of living Mafia votes; ties/no majority produce no kill. Doctor protection cancels the kill. The Detective result is private.
4. `DayResults`: the eliminated player is announced. Role reveal is configurable and enabled by default.
5. `DayDiscussion`: living players use public chat until the discussion timer expires. Dead players use their separate chat.
6. `Voting`: living players vote; they may change or remove their vote. Voting resolves early when all living players voted, or at timeout. A strict majority of all living players is required; ties/no majority mean no execution.
7. Return to `Night`, unless Citizens have eliminated every Mafia (`Citizens` win) or Mafia count is at least the living Citizens count (`Mafia` win). `GameEnded` reveals all roles.

The Doctor cannot protect the same player two nights in a row by default; this can be disabled by configuration. Leaving/disconnecting during a game starts a reconnect grace period (60 seconds by default); reconnect with the same JWT user and call `JoinRoom` to get a fresh `StateSync`.

## Error handling

REST game errors use the API's standard shape:

```json
{
  "title": "Game request rejected",
  "status": 409,
  "detail": "The room is full.",
  "errors": null,	
  "traceId": "..."
}
```

Common status codes: `400` invalid room settings, duration, target, self-vote, or game action; `401` missing/invalid/expired JWT; `403` not a room member; `404` room not found; `409` room full, already in another room, game already started, wrong phase, host-only action, repeated Doctor protection, or duplicate night action. SignalR action errors are delivered through `Error` with `{code,message}`. An expired JWT fails the connection/negotiate with HTTP `401`; refresh before connecting/reconnecting.

## Configuration

Values are read from the `Game` section in appsettings or environment variables:

- `Game__MinimumPlayers` (5), `Game__MaximumPlayers` (12)
- `Game__NightSeconds` (45), `Game__DayResultsSeconds` (10), `Game__DiscussionSeconds` (120), `Game__VotingSeconds` (45)
- `Game__ReconnectGraceSeconds` (60)
- `Game__ChatMaximumLength` (500), `Game__ChatMessagesPerWindow` (5), `Game__ChatRateWindowSeconds` (10)
- `Game__RevealEliminatedRole` (true), `Game__PreventConsecutiveDoctorProtection` (true)
- `Game__Roles__MafiaDivisor` (4), `Game__Roles__MinimumMafia` (1), `Game__Roles__SpecialRolesMinimumPlayers` (6), `Game__Roles__IncludeDoctor` (true), `Game__Roles__IncludeDetective` (true)
- `Cors__AllowedOrigins__0` must be the exact Angular origin (for example `http://localhost:4200` locally or the deployed HTTPS origin). CORS allows credentials for configured origins only.

The active room/game registry is in memory and currently assumes one API instance. Active games are lost if the process restarts; completed games, player results, and game events are persisted in SQL Server. Do not run multiple API instances behind a load balancer until shared game-state coordination is added.
