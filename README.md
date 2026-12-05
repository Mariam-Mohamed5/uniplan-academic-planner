# UniPlan – Backend API

ASP.NET Core 10 Web API for **UniPlan – Smart Academic Planning and Course Registration System**, plus the existing
`UniPlan-redesigned.html` frontend connected to it (same design, layout and navigation).

| Layer | Project | Responsibility |
|---|---|---|
| Domain | `src/UniPlan.Domain` | Entities, enums, pure rules (GPA credit limit, time-clash detection). No dependencies. |
| Application | `src/UniPlan.Application` | Services (business logic), DTOs, validators, repository/identity abstractions. No EF, no HTTP. |
| Infrastructure | `src/UniPlan.Infrastructure` | EF Core + SQL Server, ASP.NET Core Identity, JWT, OTP hashing, SMTP (MailKit), seeding. |
| API | `src/UniPlan.API` | Thin controllers (JSON only), exception middleware, Swagger, rate limiting, CORS. |
| Tests | `tests/UniPlan.Application.Tests` | xUnit tests of the business rules with in-memory fakes. |
| Frontend | `frontend/index.html` | The supplied UI, now calling the API with fetch + JWT. |

No MVC views, Razor, Blazor or server-rendered HTML. Controllers only call services; services never touch HTTP.

---

**Versions:** .NET 10 (`net10.0`), EF Core / Identity / JwtBearer 10.0.15, `dotnet-ef` 10.0.15, MailKit 4.18.2,
Swashbuckle 7.2.0 (kept on 7.x on purpose: 10.x requires Microsoft.OpenApi 2.x and different Swagger filter code).

**Windows tip:** files extracted from a downloaded zip can be blocked. Run once in the solution folder:
`Get-ChildItem -Recurse -Force | Unblock-File` (or right-click the zip → Properties → Unblock before extracting).

## 1. Quick start with Docker (recommended)

Requires Docker Desktop.

```bash
cp .env.example .env          # then change the secrets in .env
docker compose up --build
```

| What | URL |
|---|---|
| Frontend | http://localhost:8080 |
| Swagger (API docs) | http://localhost:5080/swagger |
| Captured emails (OTP codes) | http://localhost:3000 (smtp4dev) |

The API image creates the EF Core migration on first build if the repository has none, applies it at startup and seeds the data.

## 2. Local development on Windows with SQL Server

Requires the .NET 10 SDK and SQL Server (Express, Developer or LocalDB) on your machine.

**1. Connection string** – `src/UniPlan.API/appsettings.Development.json` uses Windows authentication:

```
Server=localhost;Database=UniPlan;Trusted_Connection=True;TrustServerCertificate=True
```

Change `Server=` to match your instance (the name you see in SSMS when you connect):

| Your SQL Server | Server= |
|---|---|
| Developer / default instance | `localhost` or `.` |
| SQL Server Express | `.\\SQLEXPRESS` (in JSON the backslash is doubled) |
| LocalDB (Visual Studio) | `(localdb)\\MSSQLLocalDB` |
| SQL login instead of Windows login | add `;User Id=sa;Password=...` and remove `Trusted_Connection=True` |

The `UniPlan` database is created automatically on first run (migrations + seed data).

**2. Email (needed for "Forgot password")** – see section 4.1. Without it the code cannot be delivered.

**3. Create the database migration and run (one time, in the solution folder):**

```powershell
dotnet tool restore
dotnet ef migrations add InitialCreate --project src/UniPlan.Infrastructure --startup-project src/UniPlan.API --output-dir Persistence/Migrations
dotnet run --project src/UniPlan.API          # http://localhost:5080/swagger
```

**4. Open http://localhost:5080** – in Development the API also serves `frontend/`, so the site and the API share one
address (no CORS issues). Swagger is at http://localhost:5080/swagger. Opening the HTML from Live Server or any other
`localhost` port also works in Development.

If the page says *Cannot reach the server*: the API is not running or stopped at startup – read the error in the terminal
where you ran `dotnet run` (typical causes: wrong `Server=` name, the migration was not created, SQL Server service stopped).

The frontend finds the API automatically: `http://localhost:5080/api/v1` when opened from localhost, otherwise
`<same origin>/api/v1`. To point it elsewhere set `<meta name="uniplan-api-base" content="https://api.example.edu/api/v1">`
in `frontend/index.html`.

Run the tests: `dotnet test`

## 3. Demo accounts

Created by the seeder in Development (and in the Docker demo). Passwords come from configuration, not from code.

| Role | Email | Password | Situation |
|---|---|---|---|
| Admin | admin@uni.edu | `Admin@UniPlan2026` | Log in through the **Staff sign in** page: `http://…/#staff` |
| Student | nour@uni.edu | `Student@2026` | Semester 5, GPA 3.40 (21 h limit), semesters 1–4 passed, 2 active registrations + 1 dropped |
| Student | youssef@uni.edu | `Student@2026` | Semester 3, GPA 1.80 (15 h limit), BS112/BS113/BS114 not passed → locked courses |
| Student | mariam@uni.edu | `Student@2026` | Semester 1, no GPA yet (18 h first-semester limit) |

Sample data: Computer Science plan, 47 courses, 8 semesters, **134 credit hours** (same data as the original UI),
2 sections per course, Fall 2026 (current; odd plan semesters) and Spring 2027 (even plan semesters).
Registration opens 7 days before the first seed and closes 30 days after; drop closes after 45 days.
Change the dates in **Semester and rules** if you seed earlier than you demo.

## 4. Configuration and secrets

Nothing secret is hard-coded. Production values must come from environment variables (or user-secrets / a vault):

| Setting | Environment variable | Notes |
|---|---|---|
| SQL connection | `ConnectionStrings__DefaultConnection` | |
| JWT key | `Jwt__SigningKey` | ≥ 32 characters; startup fails otherwise |
| OTP pepper | `Security__OtpPepper` | ≥ 32 characters; HMAC key for OTP hashes |
| SMTP | `Email__Host`, `Email__Port`, `Email__Security` (None/StartTls/SslOnConnect), `Email__Username`, `Email__Password`, `Email__FromAddress` | e.g. Gmail/Office 365/SendGrid SMTP |
| First admin | `Seed__AdminEmail`, `Seed__AdminPassword` | Created once at startup (secure admin creation, FR-AUTH-03) |
| Demo students | `Seed__SeedDemoStudents`, `Seed__DemoStudentPassword` | Keep `false` in production |
| CORS | `Cors__AllowedOrigins__0`, `__1`, … | Frontend origins |
| Time zone | `Academic__TimeZone` | Decides "today" for registration/drop periods (default Africa/Cairo) |
| Proxy | `ForwardedHeaders__TrustAllProxies` | `true` only when the API is reachable solely through your proxy |

`appsettings.Development.json` contains **local-only** development values; `appsettings.json` (production) has empty secrets.

### 4.1 Email (password-reset codes)

The 6-digit code is **emailed** to the user; it is never printed in the console, logs or API responses.

**Easiest way – run the setup script once** (from the solution folder):

```powershell
powershell -ExecutionPolicy Bypass -File scripts\setup-email.ps1
```

It asks for the provider (Gmail / Outlook / other), the sender address and the App Password, and stores them with
`dotnet user-secrets` (outside the project folder, never in the code). Restart the API, log in as admin and press
**Send test email** on the *Semester and rules* page. Until email is set up, "Forgot password" tells every user that
reset by email is not available yet (the same answer for every address, so it reveals nothing).

**Gmail (manual):**
1. Turn on 2-Step Verification for the Gmail account.
2. Create an App Password at https://myaccount.google.com/apppasswords (16 letters; remove the spaces).
3. Store the credentials as user-secrets (kept outside the project folder, never committed):

```powershell
cd src/UniPlan.API
dotnet user-secrets set "Email:Username" "yourname@gmail.com"
dotnet user-secrets set "Email:Password" "abcdefghijklmnop"
dotnet user-secrets set "Email:FromAddress" "yourname@gmail.com"
```

Host `smtp.gmail.com`, port `587`, `StartTls` are already set in `appsettings.Development.json`.
Outlook/Office 365: `smtp.office365.com`, 587, StartTls. In production use the `Email__*` environment variables.

**Check it:** log in as admin in Swagger and call `POST /api/v1/admin/email/test` with `{ "to": "you@example.com" }`.
It sends immediately and returns the exact SMTP error if something is wrong (e.g. `535 Username and Password not accepted`
= wrong App Password). If SMTP is not configured, the API logs a warning at startup.

## 5. API overview

All routes are under `/api/v1`. Full request/response schemas, examples and roles are in Swagger.

**Response envelope** – success: `{ "success": true, "data": …, "message": … }`;
error: `{ "success": false, "error": { "code", "message", "details", "errors" }, "traceId" }`.

| Status | When | Example codes |
|---|---|---|
| 400 | Invalid fields | `VALIDATION_FAILED` (+ `errors` per field) |
| 401 | Not logged in / bad password / revoked token | `INVALID_CREDENTIALS`, `ACCOUNT_LOCKED`, `UNAUTHORIZED` |
| 403 | Wrong role | `FORBIDDEN` |
| 404 | Not found or not yours | `NOT_FOUND` |
| 409 | Duplicate / needs confirmation / concurrent edit | `EMAIL_TAKEN`, `DUPLICATE_COURSE_CODE`, `RECORD_CHANGE_NEEDS_CONFIRMATION`, `CONCURRENT_UPDATE` |
| 422 | Business rule broken | `REGISTRATION_REJECTED` (+ `details.failures[]`), `DROP_CLOSED`, `INVALID_OTP`, `COURSE_IN_USE` |
| 429 | Rate limit | `TOO_MANY_REQUESTS` |

| Area | Endpoints | Role |
|---|---|---|
| Auth | `POST auth/register`, `POST auth/login`, `POST auth/logout`, `GET auth/me` | public / any |
| Forgot password | `POST auth/forgot-password`, `POST auth/resend-otp`, `POST auth/verify-otp`, `POST auth/reset-password` | public |
| Student profile | `GET students/me`, `GET students/me/dashboard`, `GET students/me/study-plan`, `GET students/me/progress` | Student |
| Catalog | `GET courses?search=&semester=`, `GET courses/{id}` | Student |
| Registration | `GET registrations`, `GET registrations/history`, `POST registrations/check`, `POST registrations`, `POST registrations/{id}/drop` | Student |
| Schedule | `GET schedule` | Student |
| Admin courses | `GET/POST admin/courses`, `GET/PUT admin/courses/{id}`, `PATCH …/{id}/status`, `PUT …/{id}/prerequisites`, `PUT …/{id}/plan` | Admin |
| Admin sections | `GET/POST admin/sections`, `GET/PUT/DELETE admin/sections/{id}`, `PATCH …/{id}/capacity`, `PATCH …/{id}/status`, `GET …/{id}/students` | Admin |
| Semesters & rules | `GET/POST admin/semesters`, `PUT admin/semesters/{id}`, `POST admin/semesters/{id}/set-current`, `GET/PUT admin/credit-rules`, `GET admin/study-plans`, `PUT admin/study-plans/{id}` | Admin |
| Students & registrations | `GET admin/students?search=`, `GET/PUT admin/students/{id}/record`, `GET admin/students/{id}/registrations`, `GET admin/registrations?search=&semesterId=&sectionId=` | Admin |
| Admins | `POST admin/users/admins` | Admin |
| Email check | `GET admin/email/status`, `POST admin/email/test` | Admin |

## 6. How the SRS is covered

| SRS | Implementation |
|---|---|
| FR-AUTH-01..06 | `AuthService`, Identity + JWT, roles Student/Admin, fallback "authenticated" policy, `[Authorize(Roles=…)]`; students only reach `/me` data, a foreign registration id returns 404 |
| FR-PRO-01..07 | `StudentAcademicService` (profile, dashboard) |
| FR-PLAN-01..03, 3.3.1 | `AcademicEvaluator.Evaluate` → Completed / Registered / Available / Locked / NotOffered with reasons |
| FR-CAT-01..06 | `CourseCatalogService` (sections, times, remaining seats, prerequisites) |
| FR-VAL-01..09 | `AcademicEvaluator.CheckRegistration` returns **every** failed condition; runs on the server inside the registration transaction |
| FR-CRD-01..05 | `CreditLimitPolicy`, rules stored in `GpaCreditRules`, editable; overlap/gap validation |
| FR-REG-01..09 | `RegistrationService`: check → confirm → register; drop keeps the record (status Dropped) and writes `RegistrationEvents` |
| FR-SCH-01..04 | `ScheduleService` builds the timetable from active registrations |
| FR-PRG-01..06 | Earned hours from passed courses only |
| FR-ADM-01..18 | `AdminCourseService`, `AdminSectionService`, `AdminSettingsService`, `AdminStudentService` |
| BR-11 / NFR-03 concurrency | see below |
| BR-12 | Registrations store course/section snapshots; edits that would break active registrations are rejected; courses are disabled, never deleted; sections with any registration record cannot be deleted |

**Concurrency (BR-11).** Each registration/drop runs in one transaction that (1) updates the student's row (row lock → the
same student's parallel requests run one by one, so credit-limit and time-clash checks cannot be bypassed), (2) re-loads and
re-checks every rule, (3) takes the seat with a single `UPDATE Sections SET EnrolledCount = EnrolledCount + 1 WHERE Id = @id
AND IsOpen = 1 AND EnrolledCount < Capacity` (zero rows → rejected), and (4) inserts the registration. A database check
constraint `EnrolledCount <= Capacity` and a filtered unique index (one active registration per student, course and semester)
are the final guards. Admin edits of a section use a `rowversion` token (409 on conflicting changes); capacity changes use an
atomic conditional update.

## 7. Security summary

* Passwords: ASP.NET Core Identity (PBKDF2), policy ≥ 8 chars with upper, lower and digit; lockout after 5 failures for 15 min.
* JWT (HS256, 60 min) validated for issuer, audience, lifetime and algorithm. **Logout** revokes the token's `jti`
  (stored until expiry). A **password reset** rotates the security stamp, which invalidates every older token.
* Forgot password: 6-digit code from a cryptographic RNG, stored only as HMAC-SHA256(pepper, salt:code); expires in 5 min;
  5 wrong attempts invalidate it; 60 s resend cooldown and max 5 codes/hour per account; a new code invalidates the old one;
  after verification a single-use reset token (also stored hashed, 10 min) authorizes the change; codes are never logged or
  returned; the public answer is identical for unknown emails and emails are sent from a background queue so timing does not
  reveal existence either.
* Admin accounts only from configuration at startup or by another admin (`POST admin/users/admins`).
* Per-IP rate limits: login/sign-up 10/min, password-reset endpoints 5/15 min, everything else 300/min.
* EF Core LINQ only (parameterized SQL); input validators on every write; centralized exception handling with no internal
  details in responses; CORS allow-list; security headers; secrets from environment.
* Frontend: token in `sessionStorage` (cleared when the tab closes), all server text HTML-escaped before rendering.

## 8. Frontend changes (design unchanged)

* The `<style>`, markup, navigation, Arabic/English translation layer and theme switcher are the original ones.
* Removed: demo password hashing, `localStorage` accounts/courses/registrations and all client-side business rules.
  `localStorage` now keeps only the language/theme preference.
* Added: API client (`fetch`, Bearer token, 401 → "session expired" → log in), loading indicator (3 px bar), disabled
  buttons while saving, server messages shown in the existing toast, "Forgot password?" link and three small screens in the
  existing auth card style (email → code → new password), "Student number" row in Profile, a confirmation dialog before
  logging out and a "You have been logged out." message after it.
* UX polish (no color or flow changes): loading skeletons while pages load, spinners inside buttons while saving,
  animated cards/tables/progress bars and count-up numbers on the dashboard, success/error toasts with an icon,
  error messages shown under the related field (e.g. "email already used"), show/hide password, 6-digit code box that
  submits automatically, dialogs that focus their main button and close with Esc, page titles, scroll-to-top on navigation.
  All motion is disabled for users who choose "reduce motion" in their system settings.
* Registration now asks the API to check all conditions (`POST registrations/check`) before showing the confirmation dialog,
  then registers; the server re-checks everything.

## 9. Testing

* **Unit tests:** `dotnet test` – credit-rule bands and overlap/gap detection, course statuses and lock reasons, each
  registration condition, concurrent registration (40 students, 10 seats), drop period, ownership, schedule, OTP flow
  (generic answer, hashing, expiry, attempt limit, reuse, resend cooldown, hourly cap), validators.
* **Concurrency against SQL Server:** start the API with `RateLimiting__AuthPerMinute=1000 RateLimiting__GeneralPerMinute=5000`,
  then `scripts/concurrency-test.sh http://localhost:5080/api/v1 30 5` → expects exactly 5 × 201 and no overbooking.
* **Manual checklist (Swagger or UI):** register/login/logout (old token → 401); forgot password with smtp4dev; student calling
  `/admin/*` → 403; Youssef sees BS115 locked with "Needs BS113"; full section, time clash and credit limit rejections;
  drop inside/outside the drop period; admin: duplicate code, self/circular prerequisite, capacity below enrolment,
  overlapping GPA bands, record change needing confirmation.

## 10. Deployment checklist

1. Provision SQL Server (Azure SQL, RDS or a VM) and a real SMTP provider.
2. Set all secrets from section 4 as environment variables; `Seed__SeedDemoStudents=false`.
3. Build: `docker build -t uniplan-api .` (or `dotnet publish src/UniPlan.API -c Release`).
4. Serve `frontend/` from any static host; either proxy `/api` to the API (as `deploy/nginx.conf` does) or set the meta tag and `Cors__AllowedOrigins__0`.
5. Terminate HTTPS at the proxy (HSTS is on outside Development); set `ForwardedHeaders__TrustAllProxies=true` only if the API is not publicly reachable.
6. Keep Swagger off in production unless protected (`Swagger__Enabled=false` is the default).
7. Back up the database; migrations are applied automatically at startup (`Seed__ApplyMigrations`).

## 11. Decisions and limits

* One active study plan (the SRS MVP); the model supports more (`StudyPlans`, `StudyPlanCourses`).
* A course is "offered" when it is active, in the plan and has a section in the current semester.
* A student may register a course from a later year of the plan: only passed prerequisites, seats, time clashes and the GPA credit-hour limit decide.
* Access tokens last 60 minutes; there is no refresh token, so users log in again after expiry.
* Logout revokes the current token only; a password reset signs out all sessions.

## Troubleshooting: "There is already an object named 'AcademicSettings'"

This means the database was built by an older copy of the project (different migrations), so the new
migration tries to create tables that already exist.

- **Development:** nothing to do. `Seed:ResetDatabaseIfOutOfSync` is `true` in `appsettings.Development.json`,
  so the API drops the out-of-date database and rebuilds it with the seed data (all data in it is lost).
- **Manual fix / production:** `dotnet ef database drop --force --project src/UniPlan.Infrastructure --startup-project src/UniPlan.API`, then run the API again.
- Always keep the `Persistence/Migrations` folder with the project. If you copy the project to a new folder,
  copy that folder too, or the next migration will contain the whole schema again.
