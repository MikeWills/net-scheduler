# Configuration Reference

## `appsettings.json` — committed, no secrets

```json
{
  "App": {
    "BaseUrl": ""
  },
  "ConnectionStrings": {
    "DefaultConnection": "Data Source=ncsscheduler.db"
  },
  "Email": {
    "SmtpHost": "smtp.mailgun.org",
    "SmtpPort": 587,
    "Username": "",
    "Password": "",
    "FromAddress": "noreply@yourdomain.com",
    "FromName": "NCS Scheduler",
    "UseSsl": true
  },
  "Qrz": {
    "Username": "",
    "Password": ""
  }
}
```

| Key | Purpose |
|-----|---------|
| `Qrz:Username` / `Qrz:Password` | QRZ.com account used for the **Lookup** button on the Add/Edit Net Controller form. Requires a QRZ XML Logbook Data subscription to return email addresses. Leave blank to hide the button. Set via user-secrets or environment variables, never in this file. |
| `App:BaseUrl` | Public base URL used when generating absolute links (e.g. iCal feed URLs). Leave blank in development — the app will derive the URL from the incoming request. Set to your production domain (e.g. `https://ncs.example.com`) when deploying. |

## `appsettings.Development.json` — local only, not committed to source control

```json
{
  "SeedAdmin": {
    "Email": "admin@example.com",
    "Password": "ChangeMe123!"
  }
}
```

## User Secrets — local development credential store

```bash
dotnet user-secrets set "Email:Username" "smtp-username"  --project NcsScheduler/NcsScheduler.csproj
dotnet user-secrets set "Email:Password" "smtp-password"  --project NcsScheduler/NcsScheduler.csproj
dotnet user-secrets set "Qrz:Username" "qrz-username"     --project NcsScheduler/NcsScheduler.csproj
dotnet user-secrets set "Qrz:Password" "qrz-password"     --project NcsScheduler/NcsScheduler.csproj
dotnet user-secrets list                                   --project NcsScheduler/NcsScheduler.csproj
```

Secrets are stored in `%APPDATA%\Microsoft\UserSecrets\` (Windows) or `~/.microsoft/usersecrets/` (Linux/macOS) — never inside the repo.

## Production — environment variables

Set these on your server; no file editing needed:

```bash
App__BaseUrl=https://ncs.example.com
Email__Username=your-smtp-username
Email__Password=your-smtp-password
Qrz__Username=your-qrz-username
Qrz__Password=your-qrz-password
ConnectionStrings__DefaultConnection=Data Source=/var/data/ncsscheduler.db
ASPNETCORE_ENVIRONMENT=Production
```

ASP.NET Core maps `__` (double-underscore) to `:` in config keys, so `App__BaseUrl` becomes `App:BaseUrl` and `Email__Password` becomes `Email:Password`.

> **systemd prefix:** In a systemd unit file every one of these lines must start with `Environment=` (for example `Environment=Qrz__Username=...`). A line without the prefix is silently ignored; the only trace is `Unknown key ... ignoring` in `journalctl -b _PID=1`. A missing QRZ **Lookup** button in production is usually this.

> **systemd quoting:** Values containing spaces (like `Data Source=...`) must have the entire `KEY=VALUE` pair wrapped in outer quotes in the service file:
> ```ini
> Environment="ConnectionStrings__DefaultConnection=Data Source=/opt/ncsscheduler/ncsscheduler.db"
> ```
> Using inner quotes (`Environment=KEY="value with spaces"`) passes the literal quote characters to the app and causes a startup crash.
