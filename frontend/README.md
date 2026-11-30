# JwtAuth Frontend

Angular 22 standalone frontend with register, login, Google sign-in, and a protected profile page.

## Run locally

Start the API in one terminal using the backend instructions in `../README.md`. Then:

```powershell
cd frontend
npm install
npm start
```

Open <http://localhost:4200>. Create a Google OAuth **Web application** client and put its client ID in `src/environments/environment.ts`. Set `apiBaseUrl` there to the API origin you use locally, for example `http://localhost:5284`.

In Google Cloud Console, add `http://localhost:4200` to **Authorized JavaScript origins**. Also set the same Web client ID on the API as `Auth__GoogleClientId`. The API's current Development CORS policy allows local origins; for a non-Development environment, add `http://localhost:4200` to `Cors__AllowedOrigins__0`.

## API contract note

The frontend sends the requested email/password payloads to `POST /api/auth/register` and `POST /api/auth/login`, sends Google credentials as `{ "idToken": "..." }`, refreshes with `{ "refreshToken": "..." }`, and loads the profile from `GET /api/auth/me`.

The backend currently in this repository has a different contract in `../README.md`: it provides `POST /auth/guest`, `POST /auth/google`, `POST /auth/refresh`, `POST /auth/logout`, and `GET /profile`. Its auth response is `{ userId, displayName, avatarUrl, accessToken, accessTokenExpiresAt, refreshToken, refreshTokenExpiresAt }`; the profile response is `{ userId, displayName, avatarUrl, createdAt }`. It does not currently implement email registration/login or `/api/auth/me`. To use all frontend flows with this backend, add those endpoints or align the frontend routes with the backend's implementation. The response models used by the frontend match the backend's documented response field names.

## Build

```powershell
npm run build
```
