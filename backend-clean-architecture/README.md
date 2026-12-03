# JwtAuth API

واجهة مصادقة مبنية بـ .NET 10 وClean Architecture: `JwtAuth.API` → `JwtAuth.Infrastructure` → `JwtAuth.Application` → `JwtAuth.Domain`. تستخدم ASP.NET Core Identity وSQL Server وJWT وGoogle Sign-In.

## التشغيل المحلي

1. ثبّت .NET 10 SDK وSQL Server LocalDB، ثم افتح الحل من مجلد الجذر.
2. أنشئ Google OAuth Client ID للويب (الخطوات أدناه) وضعه في `JwtAuth.API/appsettings.Development.json`. استبدل قيمة `Jwt:Key` المحلية بمفتاح عشوائي لا يقل عن 32 بايت. هذا الملف مستثنى من Git.
3. من مجلد الجذر:

```powershell
dotnet restore
dotnet ef database update --project JwtAuth.Infrastructure --startup-project JwtAuth.API
dotnet run --project JwtAuth.API
```

الـMigration الأولية `InitialCreate` موجودة ومطبقة بالفعل. عند إضافة تغييرات جديدة على الـEntities، أنشئ Migration جديدة بالأمر التالي ثم طبّقها:

```powershell
dotnet ef migrations add <MigrationName> --project JwtAuth.Infrastructure --startup-project JwtAuth.API --output-dir Persistence/Migrations
dotnet ef database update --project JwtAuth.Infrastructure --startup-project JwtAuth.API
```

قاعدة البيانات المحلية المعرفة افتراضياً هي `(localdb)\\MSSQLLocalDB`؛ عدّل `ConnectionStrings:DefaultConnection` في `JwtAuth.API/appsettings.json` عند استخدام `localhost` أو SQL Server آخر.

- Local API Base URL: `https://localhost:7233` (HTTP: `http://localhost:5166`)
- Production API Base URL: `https://mafia1801.runasp.net`.
- CORS reads `Cors:AllowedOrigins` in every environment. For production, set `Cors__AllowedOrigins__0` to the Angular frontend's exact origin (not the API URL).

## ربط الـFrontend وEndpoints اللعبة

اضبط عنوان الـAPI في إعدادات Angular حسب بيئة التشغيل، ولا تكرر العنوان داخل كل Service:

```ts
// environment.development.ts
export const environment = { apiBaseUrl: 'https://localhost:7233' };

// environment.ts / production
export const environment = { apiBaseUrl: 'https://mafia1801.runasp.net' };
```

مثال تسجيل الدخول:

```ts
this.http.post<AuthResponse>(`${environment.apiBaseUrl}/api/auth/login`, {
  email,
  password
}).subscribe(session => this.authSession.save(session));
```

للطلبات المحمية، أرسل `Authorization: Bearer <accessToken>`، واستخدم HTTP Interceptor لإضافة التوكن وتجديده تلقائياً. أمثلة Google Sign-In وInterceptor موجودة أدناه. CORS لازم يسمح بعنوان موقع Angular المنشور؛ راجع [إعدادات CORS والإنتاج](#cors-والإعدادات).

| Method | URL | Auth | الاستخدام |
|---|---|---|---|
| POST | `/api/auth/register` | لا | إنشاء حساب وإرجاع Tokens |
| POST | `/api/auth/login` | لا | تسجيل الدخول وإرجاع Tokens |
| POST | `/api/auth/google` | لا | تسجيل الدخول باستخدام Google ID Token |
| POST | `/api/auth/refresh-token` | لا، يحتاج Refresh Token في الـbody | تجديد الجلسة |
| GET | `/api/auth/me` | نعم، Bearer JWT | بيانات المستخدم الحالي |
| POST | `/api/rooms` | نعم، Bearer JWT | إنشاء غرفة لعبة |
| POST | `/api/rooms/join` | نعم، Bearer JWT | الانضمام لغرفة برمزها |
| POST | `/api/rooms/{code}/leave` | نعم، Bearer JWT | مغادرة الغرفة |
| GET | `/api/rooms/{code}` | نعم، Bearer JWT | حالة الغرفة قبل بدء اللعبة |
| GET | `/api/games/history` | نعم، Bearer JWT | آخر الألعاب المكتملة للمستخدم |
| GET | `/api/players/me/stats` | نعم، Bearer JWT | إحصائيات اللاعب |
| SignalR | `/hubs/game` | نعم، JWT عبر `accessTokenFactory` | اللعب الفوري والشات والتصويت |

تفاصيل كل الطلبات والاستجابات وطرق وأحداث SignalR موجودة في [دليل ربط Mafia API مع Angular](docs/GAME_API.md).

## Endpoints المصادقة

| Method | URL | Auth |
|---|---|---|
| POST | `/api/auth/register` | لا |
| POST | `/api/auth/login` | لا |
| POST | `/api/auth/google` | لا |
| POST | `/api/auth/refresh-token` | لا (يحتاج Refresh Token في الـbody) |
| GET | `/api/auth/me` | نعم، Bearer JWT |

## أمثلة الاستخدام

كل أسماء الحقول في JSON بصيغة camelCase. الـAPI يقبل أيضاً PascalCase دون حساسية لحالة الأحرف.

### `POST /api/auth/register`

```json
{
  "fullName": "Sam Example",
  "email": "sam@example.com",
  "password": "StrongPass1",
  "confirmPassword": "StrongPass1"
}
```

استجابة 200 ناجحة (يصدر Refresh Token أيضاً لتسهيل استمرار الجلسة):

```json
{
  "accessToken": "eyJ...",
  "refreshToken": "random-one-time-refresh-token",
  "expiresAtUtc": "2026-11-30T06:00:00Z",
  "user": { "id": "user-id", "fullName": "Sam Example", "email": "sam@example.com" }
}
```

مثال Validation 400 عند عدم تطابق كلمة المرور: `{"title":"Validation failed","status":400,"detail":"One or more validation errors occurred.","errors":{"ConfirmPassword":["Password and confirmation do not match."]},"traceId":"..."}`. البريد المستخدم سابقاً يرجع 409 بنفس الشكل الموحد.

### `POST /api/auth/login`

```json
{ "email": "sam@example.com", "password": "StrongPass1" }
```

نجاح 200: نفس شكل استجابة التسجيل، وتتضمن `accessToken` و`refreshToken` و`user`. بيانات دخول خاطئة ترجع 401: `{"title":"Request failed","status":401,"detail":"Email or password is incorrect.","errors":null,"traceId":"..."}`. بريد أو كلمة مرور ناقصة/غير صالحة ترجع 400 مع تفاصيل `errors`.

### `POST /api/auth/google`

```json
{ "idToken": "eyJ...Google-ID-token-from-the-client..." }
```

نجاح 200: نفس شكل استجابة المصادقة؛ حساب Google جديد يُنشأ تلقائياً من الاسم والبريد الموثقين. Token غير صالح أو Audience خاطئة ترجع 401، وغياب `idToken` يرجع 400 مع `errors.IdToken`.

### `POST /api/auth/refresh-token`

```json
{ "refreshToken": "random-one-time-refresh-token" }
```

نجاح 200: استجابة مصادقة جديدة بـAccess Token وRefresh Token جديدين؛ الـRefresh Token السابق يُلغى ولا يعاد استخدامه. Token منتهي/مستخدم/غير صحيح يرجع 401، وغياب الحقل يرجع 400.

### `GET /api/auth/me`

لا يوجد Request Body. أرسل Access Token في Authorization. نجاح 200:

```json
{ "id": "user-id", "fullName": "Sam Example", "email": "sam@example.com" }
```

بدون token أو مع token منتهي/غير صالح تكون الاستجابة 401 من نظام Bearer Authentication.

## تنسيق الأخطاء وإرسال JWT

كل أخطاء الـAPI الناتجة عن التحقق أو منطق المصادقة أو الاستثناءات غير المتوقعة تستخدم الشكل التالي:

```json
{
  "title": "Validation failed",
  "status": 400,
  "detail": "One or more validation errors occurred.",
  "errors": { "Email": ["'Email' is not a valid email address."] },
  "traceId": "00-..."
}
```

`errors` تكون `null` إذا لم توجد أخطاء حقول. استجابة 401 الصادرة من middleware أو Bearer handler قد تختلف في حقول التفاصيل، لكنها تحتفظ بكود HTTP 401. أرسل الـAccess Token فقط مع الطلبات المحمية:

```http
Authorization: Bearer <token>
```

## تسجيل الدخول بجوجل من الواجهة

أنشئ OAuth Client ID من Google Cloud Console → APIs & Services → Credentials، اختر OAuth client من نوع Web application، وأضف نطاقات الواجهة إلى Authorized JavaScript origins. ضع Client ID في `JwtAuth.API/appsettings.Development.json` تحت `Google:ClientId`. الخادم يتحقق من التوقيع و`Audience` بواسطة `GoogleJsonWebSignature.ValidateAsync` ويرفض البريد غير الموثق.

مثال Google Identity Services JavaScript/TypeScript (حمّل `https://accounts.google.com/gsi/client`):

```ts
google.accounts.id.initialize({
  client_id: 'YOUR_GOOGLE_CLIENT_ID.apps.googleusercontent.com',
  callback: async ({ credential }) => {
	const response = await fetch('https://localhost:7233/api/auth/google', {
	  method: 'POST',
	  headers: { 'Content-Type': 'application/json' },
	  body: JSON.stringify({ idToken: credential })
	});
	if (!response.ok) throw new Error(`Google login failed: ${response.status}`);
	const session = await response.json();
	// احفظ التوكنات في مخزن آمن واستخدم accessToken للطلبات المحمية.
  }
});
google.accounts.id.renderButton(document.getElementById('google-button')!, { theme: 'outline' });
```

مثال Angular بعد الحصول على `credential` عبر Google Identity Services:

```ts
this.http.post<AuthResponse>('/api/auth/google', { idToken: credential }).subscribe({
  next: session => this.authSession.save(session),
  error: error => console.error('Google login failed', error)
});
```

## انتهاء JWT وRefresh Token

عند استجابة 401 لطلب محمي، أرسل `POST /api/auth/refresh-token` مع الـRefresh Token الحالي. خزّن الاستجابة الجديدة، أعد الطلب الأصلي مرة واحدة بالتوكن الجديد، ثم أخرج المستخدم إذا فشل التجديد. مثال Angular functional interceptor مبسط (يفترض أن `AuthSession` يحتفظ بالتوكنات وأن endpoint refresh لا يمر مجدداً عبر هذا المسار):

```ts
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  const session = inject(AuthSession);
  const accessToken = session.accessToken();
  const authorized = accessToken
	? request.clone({ setHeaders: { Authorization: `Bearer ${accessToken}` } })
	: request;

  return next(authorized).pipe(catchError(error => {
	if (error.status !== 401 || request.url.endsWith('/api/auth/refresh-token')) {
	  return throwError(() => error);
	}
	return session.refresh().pipe(
	  switchMap(tokens => {
		session.save(tokens);
		return next(request.clone({ setHeaders: { Authorization: `Bearer ${tokens.accessToken}` } }));
	  }),
	  catchError(refreshError => {
		session.clear();
		return throwError(() => refreshError);
	  })
	);
  }));
};
```

`refresh()` يرسل `{ refreshToken: ... }` إلى `/api/auth/refresh-token`. الـRefresh Token دوّار ويُستخدم مرة واحدة؛ خزّنه في تخزين آمن مناسب لتطبيقك، ولا تضعه في URL أو سجلات المتصفح.

## CORS والإعدادات

- للتطوير المحلي: الواجهة تعمل عادةً على `http://localhost:4200` والـAPI على `https://localhost:7233`. عند استخدام HTTP محلياً حدّث `apiBaseUrl` إلى `http://localhost:5166`.
- في الإنتاج: عنوان الـAPI هو `https://mafia1801.runasp.net`. غيّر `apiBaseUrl` في إعداد بناء Angular الإنتاجي إلى هذا العنوان، واضبط `Cors__AllowedOrigins__0` في الاستضافة على أصل موقع Angular نفسه (مثال: `https://your-angular-site.example`، من غير مسار `/`). لا تضع عنوان الـAPI كقيمة CORS؛ المطلوب عنوان موقع الواجهة.
- CORS يسمح بالـHeaders والـMethods والـCredentials للأصول المحددة فقط؛ لازم يطابق العنوان والبروتوكول والمنفذ ما يستخدمه المتصفح.
- إعدادات JWT العامة (Issuer, Audience, مدد الصلاحية) واتصال قاعدة البيانات في `JwtAuth.API/appsettings.json`.
- On MonsterASP.NET set `Jwt__Key` to a secret of at least 32 bytes, `Authentication__Google__ClientId` for Google sign-in, and `ConnectionStrings__DefaultConnection` when overriding the database connection.
- The local JWT key, connection string, and Google Client ID belong in ignored `JwtAuth.API/appsettings.Development.json`; this file is excluded from publish output. Use `appsettings.example.json` as a template. Production must supply the JWT key through `Jwt__Key`.

## Production

- Base URL: `https://mafia1801.runasp.net`
- Swagger UI: `https://mafia1801.runasp.net/swagger/index.html`
- OpenAPI JSON: `https://mafia1801.runasp.net/swagger/v1/swagger.json`
- MonsterASP.NET environment variables (placeholder values only):
  - `ConnectionStrings__DefaultConnection` = `<SQL_SERVER_CONNECTION_STRING>`
  - `Jwt__Key` = `<RANDOM_SECRET_AT_LEAST_32_BYTES>`
  - `Jwt__Issuer` = `<JWT_ISSUER>` (default: `JwtAuth.API`)
  - `Jwt__Audience` = `<JWT_AUDIENCE>` (default: `JwtAuth.Client`)
  - `Jwt__ExpiryMinutes` = `<ACCESS_TOKEN_EXPIRY_MINUTES>` (default: `15`)
  - `Jwt__RefreshTokenExpiryDays` = `<REFRESH_TOKEN_EXPIRY_DAYS>` (default: `7`)
  - `Authentication__Google__ClientId` = `<GOOGLE_WEB_CLIENT_ID>`
  - `Cors__AllowedOrigins__0` = `<FRONTEND_ORIGIN>` (default: `http://localhost:4200`)
- The production startup validates `ConnectionStrings:DefaultConnection`, `Jwt:Key` (32 UTF-8 bytes minimum), `Jwt:Issuer`, and `Jwt:Audience`. Its exception names missing/invalid keys only; secret values are never included. Google ClientId is optional for startup and required only to use Google sign-in.
- IIS stdout diagnostics are enabled by `JwtAuth.API/web.config` and write under `JwtAuth.API/logs/stdout*`. Retrieve the log from the host after a 500.30, inspect it privately, then disable stdout logging after diagnosis because logs may contain sensitive runtime details.
- `appsettings.Development.json` is ignored by Git and excluded from publish output. Do not publish real credentials. Rotate any credentials that may have been exposed.

## Mafia Game Backend

The backend now contains the first playable server-authoritative game flow, added to this solution without replacing the existing JWT authentication API.

- Domain rules and state machine are in `JwtAuth.Domain`; room coordination/configuration and shared DTOs are in `JwtAuth.Application`; SignalR/REST endpoints and timers are in `JwtAuth.API`; SQL Server persistence is in `JwtAuth.Infrastructure`.
- Game lobby REST routes, authenticated SignalR hub, private Mafia/dead chat groups, public living-player chat, role-specific state sync, phase timers, reconnect grace, host succession, room/history/statistics endpoints are implemented.
- Active games are held in memory and require a single API instance. Completed games, player outcomes, and recorded game events are persisted in SQL Server. Active games are lost if the API restarts; multi-instance shared game state is not implemented.
- Added `AddMafiaGameTables` migration for `Games`, `GamePlayers`, and `GameEvents`. It was applied to LocalDB only; no production/MonsterASP database was updated.
- The Domain xUnit suite currently has 19 tests covering role distribution, game phases, majority/tie resolution, Doctor/Detective behavior, winning conditions, host succession, disconnect expiration, and invalid actions.
- Full frontend request/event shapes and a SignalR Angular example are in [docs/GAME_API.md](docs/GAME_API.md).

### Build and test

From the solution root:

```powershell
dotnet build
dotnet test
```

To run only the game-engine tests:

```powershell
dotnet test JwtAuth.Domain.Tests/JwtAuth.Domain.Tests.csproj
```

#   A p i M a f i a  
 