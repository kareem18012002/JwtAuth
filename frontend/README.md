# JwtAuth Frontend

Angular 22 standalone frontend with register, login, Google sign-in, and a protected profile page.

## Run locally

Start the API in one terminal using the backend instructions in `../README.md`. Then:

```powershell
cd frontend
npm install
npm start
```

Open <http://localhost:4200>. The API base URL is set to `https://localhost:7233` in `src/environments/environment.ts`. Create a Google OAuth **Web application** client and put its client ID in the same file.

In Google Cloud Console, add `http://localhost:4200` to **Authorized JavaScript origins**. Also set the same Web client ID on the JwtAuth API as `Auth__GoogleClientId` (or its equivalent setting). Ensure that API permits `http://localhost:4200` through CORS; the separate Mafia API source beside this frontend does not configure CORS for JwtAuth.

## API contract note

The frontend follows the live JwtAuth Swagger contract at `https://localhost:7233/swagger/index.html`: it sends the requested email/password payloads to `POST /api/auth/register` and `POST /api/auth/login`, sends Google credentials as `{ "idToken": "..." }`, refreshes with `{ "refreshToken": "..." }`, and loads the profile from `GET /api/auth/me`.

The API response contracts are `{ accessToken, refreshToken, expiresAtUtc, user: { id, fullName, email } }` for authentication and `{ id, fullName, email }` for `/api/auth/me`. The API source bundled in the parent folder belongs to a separate Mafia API and has a different contract; run the JwtAuth API shown in Swagger for this client.

## Build

```powershell
npm run build
```
