# Mafia API (.NET 10)

REST API and SignalR hub for the Flutter Mafia game. The server owns identities, membership, role assignment, private roles, night actions, elimination, voting, win checks, timers and room broadcasts. Clients receive only public room state and their own secret role/action result.

## Run locally

From this directory in PowerShell:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project .\Mafia.Api.csproj
```

- Swagger UI: `http://localhost:5284/swagger/index.html`
- Health: `http://localhost:5284/health`
- SignalR hub: `http://localhost:5284/hubs/rooms`
- SQLite file: `App_Data/mafia.db` (single API instance; keep the directory on a persistent disk).

Development uses a local-only signing key from `appsettings.Development.json`. Do not use it outside a developer machine.

## Authentication and deployment configuration

Guest sign-in is ready. For Google sign-in, set the OAuth **Web client ID** used by the mobile app:

```powershell
$env:Auth__GoogleClientId = 'your-web-client-id.apps.googleusercontent.com'
```

Production must set strong, private environment values for at least:

- `Auth__SigningKey`: randomly generated secret, minimum 32 bytes.
- `Auth__Issuer` and `Auth__Audience`: the values your deployment will use consistently.
- `Auth__GoogleClientId`: required for Google login.
- `ConnectionStrings__Mafia`: persistent SQLite connection string for the current implementation.
- `Cors__AllowedOrigins__0`: only if a web client needs CORS. Native Flutter clients do not need browser CORS.

Deploy behind HTTPS. Do not commit production keys or OAuth secrets. Access JWTs expire after 20 minutes; refresh tokens are rotated and stored as SHA-256 hashes. Guest creation is IP rate-limited; room-code reads are rate-limited to reduce code guessing; chat is limited to 12 messages per minute per authenticated player.

## Routes

| Route | Purpose |
|---|---|
| `POST /auth/guest`, `/auth/google` | Guest or verified Google sign-in |
| `POST /auth/refresh`, `/auth/logout` | Rotate or revoke refresh token |
| `GET /profile`, `PUT /profile` | Private account profile |
| `POST /rooms` | Create a room; body is optional, defaults to 8 slots |
| `GET /rooms/{code}` | Public room snapshot; never includes roles |
| `POST /rooms/{code}/join`, `/leave` | Join or leave, restore membership on reconnect |
| `PUT /rooms/{code}/presence` | Explicit connectivity heartbeat/status |
| `PUT /rooms/{code}/settings` | Host-only lobby settings |
| `POST /rooms/{code}/start`, `/rematch` | Host-only start and replay |
| `GET /rooms/{code}/state` | Public state plus only the caller's role, results and mafia teammates if applicable |
| `GET /rooms/{code}/results` | End-game role reveal for room members only |
| `POST /rooms/{code}/night/action` | Submit a role-based private night target |
| `POST /rooms/{code}/vote` | Submit or change the caller's ballot |
| `GET|POST /rooms/{code}/chat` | Phase/role-restricted chat |
| `GET /hubs/rooms` | Authenticated SignalR room events |

SignalR client method: `JoinRoom(code)`. Events include `RoomUpdated`, per-user `YourRole`, and role-filtered `ChatMessage`. Mafia messages are sent only to currently connected, living mafia accounts, never to a room-wide group.

Roles and action results are never returned by the room list endpoint. Mafia messages are dispatched to each currently connected, living mafia account; they are never broadcast to the full room. User input and room settings are validated on the server; phase deadlines advance in the hosted timer service.

## Angular frontend

The Angular client lives in `frontend/`. See [frontend/README.md](frontend/README.md) for setup, Google OAuth configuration, and the current auth endpoint compatibility note.

## Storage scope

SQLite and the in-process room lock work for local development and a single-server MVP. Before running multiple API instances or expecting high availability, migrate to a managed relational database (for example PostgreSQL), add shared distributed coordination, and use EF Core migrations instead of `EnsureCreated`.
