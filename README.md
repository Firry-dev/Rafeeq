# Rafeeq — local development

Rafeeq is a bilingual Arabic/English charity donation platform with an ASP.NET Core API, SQL Server database, ASP.NET Core Identity cookies, and a responsive frontend. Its public homepage introduces the platform. Project exploration is available through the authenticated Donor workspace. Development-only features include realistic seeded data, automatically activated and signed-in new accounts, four one-click demo sign-in buttons backed by real Identity accounts, a protected donation status testing helper, and Paymob Sandbox checkout. Production email confirmation and payment restrictions remain in effect; production payment confirmation remains intentionally undefined and live processing is disabled.

## Software to install on Windows

1. **.NET 10 SDK or newer** (the SDK includes the .NET runtime and CLI): install the x64 .NET 10 SDK from Microsoft's .NET downloads page. A newer SDK that supports targeting `net10.0` also works.
2. **Visual Studio 2022** with the **ASP.NET and web development** workload, which supplies IIS Express. The project can also be edited in VS Code, but VS Code is optional; IIS Express is the selected local frontend host.
3. **SQL Server Express LocalDB**. Install SQL Server Express and select its LocalDB feature, or install the LocalDB package from Microsoft's SQL Server downloads. No full SQL Server service or SQL Server Management Studio is required for the first run.
4. **PowerShell 7 or Windows PowerShell 5.1** (included with Windows) to run the setup script.

The repository uses IIS Express for the separate static frontend and Kestrel for the ASP.NET Core API. The frontend uses IIS Express's supported local HTTP path (`http://localhost:5500`); the API remains HTTPS (`https://localhost:7292`) and uses Secure, HTTP-only cookies. LocalDB is started by the setup script. The API's local HTTPS requires the ASP.NET Core developer certificate; run `dotnet dev-certs https --trust` if the browser reports a certificate warning.

## First run

Open PowerShell in the repository folder and run:

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\scripts\Setup-Development.ps1
```

The script starts LocalDB, restores the repository's EF tool, runs the API's Development setup command (applies EF migrations and idempotently seeds realistic connected sample data), then starts the API and IIS Express. Each demo account has a strong password stored as an Identity hash in SQL Server and an encrypted copy in the current Windows user's LocalAppData credential vault. Setup never prints passwords. To see or copy them, run `scripts\Show-DevelopmentCredentials.ps1`; it opens a local window and decrypts them only into that window. Passwords remain stable while the protected vault is available. If the vault is missing or a stored password no longer matches, Development setup provisions new passwords for these four demo accounts only, preserving their Identity IDs and roles, then stores them in the vault. Development verification and password-reset emails are stored in a separate encrypted local inbox; run `scripts\Show-DevelopmentEmails.ps1` to view them in a local window.

Open **http://localhost:5500**. API health is **https://localhost:7292/health**. The four interactive Development test emails are `admin@rafeeq.test`, `donor@rafeeq.test`, `organization@rafeeq.test`, and `finance@rafeeq.test`. On the login page, Development also shows **Login as Admin**, **Login as Donor**, **Login as Organization Manager**, and **Login as Finance Manager**. Each button asks the Development API to sign in the matching real Identity account; no password is sent to the browser. The API returns no demo-login options in Production. A locked sample contributor is also seeded to demonstrate group participation; it cannot sign in. Normal login retrieves each account's single database-assigned Identity role and directs the account to its role route. Production never runs development seed data or provisions these accounts.

Setup can also be run without starting servers:

```powershell
.\scripts\Setup-Development.ps1 -NoLaunch
```

To verify Phase 1 sign-in and role routing after setup, run:

```powershell
.\scripts\Verify-Phase1.ps1
```

The verification script reads the encrypted credential vault into process memory and does not print account passwords.

In Development, newly registered Donor and Organization Manager accounts are email-confirmed and signed in immediately; no email-verification message is sent. Each API startup also confirms any existing Development account whose `EmailConfirmed` value is false. Production keeps the Identity confirmed-email requirement and sends the existing verification email. Password recovery continues to use the configured development email inbox in Development.

The public homepage at `/` includes the platform introduction, features, giving journey, donor and organization guidance, and the financial-transparency explanation. It does not display project cards or catalog data. After signing in as a Donor, use **Explore projects** in the role sidebar to browse approved projects from the API. Project detail pages remain public and expose only approved project information and public summaries.

The focused Development account-activation check creates a uniquely named disposable LocalDB, marks an existing seeded account unconfirmed, reruns the Development setup, and verifies account activation, login, immediate registration sign-in, and absence of a verification email. It does not use the application's normal Development database:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Verify-DevelopmentRegistration.ps1
```

The role-only authorization matrix can also be checked without entering account passwords:

```powershell
.\scripts\Verify-RoleAuthorization.ps1
```

Its diagnostic endpoint exists only in the Development environment and verifies each seeded account has exactly its assigned role and is authorized only for that role's route policy.

Public project, transparency, privacy, group-expiration, and anonymous-access checks can be run with `scripts\Verify-Phase2Public.ps1` while the API is running. The end-to-end role workflow suite uses a uniquely named LocalDB database and protected in-process test credentials:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Verify-Phase2Workflows.ps1
```

The workflow suite covers role login and denials, donor direct/group donations and idempotency, eight concurrent identical direct-donation requests, organization ownership and milestone/media/expense workflows, Admin reviews/category/audit behavior, Finance review/private-document access, account verification/recovery, internal webhook security checks, and an isolated SQL backup/restore drill. Its output contains test outcomes, not generated passwords or secret values.

While the API is running, an additional read-only smoke load can be measured with:

```powershell
.\scripts\Verify-ApiSmokeLoad.ps1
```

It sends 50 health requests and 50 public project-catalog requests in batches of 10. The current local run returned HTTP 200 for all requests; these measurements are a smoke check, not a sustained production-capacity benchmark.

For real-browser checks, start the frontend/API, then open a separate Edge or Chrome instance on a debugging port, for example:

```powershell
Start-Process msedge.exe -ArgumentList @('--remote-debugging-port=9226',"--user-data-dir=$env:TEMP\RafeeqBrowser",'http://localhost:5500/')
.\scripts\Verify-BrowserPages.ps1 -CdpPort 9226 -ScreenshotPrefix edge-
```

The script reads the encrypted Development credential vault into managed process memory without writing or printing passwords. It checks all role dashboards, all public/auth pages, Arabic/English direction and themes, desktop/tablet/mobile layout, and saved preferences. Browser screenshots are written under `.browser-verification`.

The protected credential and email vaults remain outside the repository and bound to the Windows account that ran setup. API logs do not contain credentials, verification tokens, or password-reset tokens. Private sample expense documents are under `Backend\Rafeeq.API\App_Data\PrivateExpenseDocuments`, outside the public frontend directory.

## Seed behavior and scope notes

Development seeding is guarded by `ASPNETCORE_ENVIRONMENT=Development` and `DevelopmentSeed:Enabled`; it uses stable natural-key lookups so rerunning setup does not duplicate records. It includes all four test roles, approved/pending organizations and projects, confirmed/pending/rejected donations, project follows, group donations, milestones and updates, public sample media, expense review states, private fictional invoices linked to approved, pending, and rejected expense records, and audit history. The Finance dashboard and downloadable CSV summary use API values calculated from actual records: confirmed donations count, approved expenses are deducted, and remaining balance is confirmed donations minus approved expenses. Donation status testing is a separately protected Development-only feature. Paymob Sandbox payment attempts are created only through provider-originated checkout/callback flows; successful attempts do not confirm Donation records. Production donations remain Pending until a confirmation rule is separately approved.

The approved ERD and API support private expense documents, expense review evidence, and financial summaries. They do not define donation receipt records, organization verification-document records, or project-document records. The implementation does not invent those document relationships or workflows.

Project rejection reasons use the existing ERD attribute `Project.RejectionReason`. Approved ERD additions include the user-approved Project Follow relationship, Donation Payment Attempt entity, and Donation request-idempotency key. The relationship map is recorded in [Phase-1-ERD.md](Documentation/Phase-1-ERD.md). Production payment processing and donation confirmation remain disabled pending a separately approved rule and provider configuration.

## Paymob Sandbox configuration (optional)

Provider checkout requires a Paymob Sandbox account and its Sandbox public key, secret key, Integration ID, and HMAC secret. Keep the API secret and HMAC secret on the backend in .NET user-secrets; do not put them in source files or frontend configuration. Paymob supplies these credentials in its integration setup, and the Webhook URL is configured in the Paymob dashboard. [Paymob credential setup](https://developers.paymob.com/paymob-docs/need-help/setup-guides/getting-integration-credentials)

For local webhook delivery, install ngrok for Windows, add the ngrok account token to its local agent, and expose API port 5288 with `ngrok http 5288`. ngrok gives the local HTTP API a public HTTPS URL; use the displayed URL plus `/api/webhooks/paymob` as the Notification URL. The ephemeral URL changes when a new tunnel starts, so update the Notification URL and the local secret setting for each session. [ngrok Windows install](https://ngrok.com/download/windows), [ngrok quick start](https://ngrok.com/docs/start)

From the repository folder, store the values locally (replace placeholders in your own PowerShell session):

```powershell
dotnet user-secrets init --project .\Backend\Rafeeq.API\Rafeeq.API.csproj
dotnet user-secrets set "Paymob:Mode" "Sandbox" --project .\Backend\Rafeeq.API\Rafeeq.API.csproj
dotnet user-secrets set "Paymob:PublicKey" "<sandbox-public-key>" --project .\Backend\Rafeeq.API\Rafeeq.API.csproj
dotnet user-secrets set "Paymob:SecretKey" "<sandbox-secret-key>" --project .\Backend\Rafeeq.API\Rafeeq.API.csproj
dotnet user-secrets set "Paymob:IntegrationId" "<sandbox-integration-id>" --project .\Backend\Rafeeq.API\Rafeeq.API.csproj
dotnet user-secrets set "Paymob:HmacSecret" "<sandbox-hmac-secret>" --project .\Backend\Rafeeq.API\Rafeeq.API.csproj
dotnet user-secrets set "Paymob:NotificationUrl" "https://<your-ngrok-host>/api/webhooks/paymob" --project .\Backend\Rafeeq.API\Rafeeq.API.csproj
```

Do not paste the values into chat, terminal transcripts, logs, or screenshots. The real provider checkout and callback have not been exercised in this environment. Automated internal webhook signature tests use synthetic payloads and are explicitly not provider-generated payment results. No test or Sandbox success confirms the Donation business status.

## Local database backup and recovery

Install Microsoft's SQL Server command-line utilities (or SQL Server Management Studio if you prefer a GUI) for manual local backup operations. Start LocalDB, then use PowerShell to create a backup in your Windows profile:

```powershell
$backupFile = Join-Path $env:USERPROFILE 'RafeeqElKhair-backup.bak'
sqlcmd -S '(localdb)\MSSQLLocalDB' -E -Q "BACKUP DATABASE [RafeeqElKhair] TO DISK = N'$backupFile' WITH COPY_ONLY"
```

To restore, stop the app first and confirm the backup file is the one you intend to restore. Restore replaces the current local database contents:

```powershell
$backupFile = Join-Path $env:USERPROFILE 'RafeeqElKhair-backup.bak'
sqlcmd -S '(localdb)\MSSQLLocalDB' -E -Q "ALTER DATABASE [RafeeqElKhair] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; RESTORE DATABASE [RafeeqElKhair] FROM DISK = N'$backupFile' WITH REPLACE, RECOVERY; ALTER DATABASE [RafeeqElKhair] SET MULTI_USER"
```

The isolated test suite exercises backup and restore against a uniquely named disposable database. The manual restore command above replaces the selected local database, so confirm its target and backup before using it.

The complete SRS ID-to-page/API/role/verification mapping is in [Requirements-Traceability.csv](Documentation/Requirements-Traceability.csv). The verification column identifies the relevant automated or browser check; it does not imply every possible acceptance scenario has passed.
