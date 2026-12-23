# HR Recruitment — .NET 11 migration playbook

This document is the integration guide for moving **HR.sln** (`HR.Web` MVC monolith) from **.NET Framework 4.0 / MVC 4 / EF 5** to **.NET 11 ASP.NET Core MVC** with **EF Core 11** and **Microsoft.Data.SqlClient**.

## Integration branch policy

| Rule | Detail |
| --- | --- |
| **Integration branch** | `net11` in [A101llanW/Recruitment-module](https://github.com/A101llanW/Recruitment-module) |
| **PR target** | Open every migration PR against **`net11` only** — not `main` |
| **Merge to `main`** | Only after the full migration on `net11` is verified **and** [nanosoft.africa](https://nanosoft.africa) supports the **.NET 11 Hosting Bundle** (see final step in the migration plan) |
| **TFM** | `net11.0` |
| **SDK** | `11.0.1` (pin in `global.json` when the solution is converted) |

`main` continues to ship the current Framework 4.0 application until `net11` is merged.

## Current vs target stack

| Area | Today (Framework) | Target (.NET 11) |
| --- | --- | --- |
| Web | ASP.NET MVC 4, `Global.asax`, `packages.config` | ASP.NET Core MVC, `Program.cs`, SDK-style `HR.Web.csproj` |
| Data | EF 5 (`HrContext`, SQL scripts for schema) | EF Core **11**, migrations policy documented alongside `Infrastructure/Database` scripts |
| SQL client | `System.Data.SqlClient` (via EF 5) | **Microsoft.Data.SqlClient** |
| Config | `HR.Web/Web.config` (local, **gitignored**) + `Web.Debug.config` / `Web.Release.config` transforms | `appsettings.json`, environment-specific `appsettings.*.json`, **`Web.config.example`** for IIS/operators |
| Outbound HTTP | `HttpWebRequest`, `Microsoft.Net.Http`, TLS pin via `ServicePointManager` | **`IHttpClientFactory` + `HttpClient`** |
| Email | `System.Net.Mail.SmtpClient` | **MailKit** or .NET SMTP APIs |
| CI | Codacy workflow only | **windows-latest**, `setup-dotnet` **11.x**, build `HR.sln`, run `tests/HR.Web.Tests` |
| IIS | .NET Framework 4.0 app pool, `aspnet_regiis` era | **`dotnet publish` + ASP.NET Core Module (ANCM)**, **.NET 11 Hosting Bundle** |

## Monolith port strategy

`HR.Web` stays a **single deployable web project** (no microservice split in this migration). Work proceeds in small PRs:

1. Documentation and config templates (this playbook, then `Web.config.example` + appsettings skeleton).
2. SDK-style project + EF Core 11 data layer.
3. `Program.cs` startup (routes, filters, bundles, tenant helpers, auth parity).
4. Controllers and views in logical slices.
5. LinkedIn import and SMTP on modern APIs.
6. Config cutover (`AppConfig` → `IConfiguration`), tests, IIS publish scripts, cleanup.

Feature behavior (tenant routing, security flows, pagination ~10 rows + “view more”) should match the Framework app unless a PR explicitly documents an intentional change.

## Configuration: gitignored `Web.config` and cutover

| File | Role |
| --- | --- |
| `HR.Web/Web.config` | **Not in git** (see `.gitignore`). Holds connection strings, keys, and machine-local settings on Framework today. |
| `HR.Web/Web.Debug.config` | MSBuild transform for Debug builds (see mapping below). |
| `HR.Web/Web.Release.config` | MSBuild transform for Release / `Sync-Publish.ps1` output. |
| `HR.Web/Web.config.example` | Sanitized Framework template; copy to gitignored `Web.config`. |
| `HR.Web/secrets.config.example` | Sanitized SMTP/API keys; copy to gitignored `secrets.config`. |
| `appsettings.json` / `appsettings.Production.json` | *(Later migration PRs)* Shared and production settings after ASP.NET Core hosting lands. |
| `HR.Web/appsettings.Development.json` | Development skeleton (placeholder values; not used by Framework 4.0). |

**Do not commit** real `Web.config`, `SystemEncryptionKey` values, SMTP passwords, or connection strings with secrets.

### Mapping: `Web.Debug.config` / `Web.Release.config` → appsettings

Use this table when porting settings in later PRs (`AppConfig.cs` → `IConfiguration`).

| Transform source | Keys / elements | Appsettings target (conceptual) |
| --- | --- | --- |
| **Web.Debug.config** | `AppEnvironment` = `Remote/Dev` | `AppEnvironment` in `appsettings.Development.json` |
| **Web.Debug.config** | `SystemEncryptionKey` (empty placeholder) | `SystemEncryptionKey` — user secrets / env / deployed config only |
| **Web.Debug.config** | `AllowInsecureDefaultEncryptionKey` | Same key in Development; **never** `true` in Production |
| **Web.Debug.config** | `customErrors mode="Off"`, `compilation debug="true"` | Development exception page / `DetailedErrors`; no production equivalent |
| **Web.Debug.config** | `httpErrors` detailed / PassThrough | Development-friendly error middleware |
| **Web.Release.config** | `AppEnvironment` = `Production` | `appsettings.Production.json` |
| **Web.Release.config** | `ExternalBaseUrl` (e.g. Hirehub URL) | `ExternalBaseUrl` in Production |
| **Web.Release.config** | `SystemEncryptionKey` required | Deployment doc + secret store; no hardcoded fallback in Release |
| **Web.Release.config** | `customErrors` On, 404/500 routes | Exception handler + status code pages in ASP.NET Core |
| **Web.Release.config** | `compilation debug="false"` | Release publish / `ASPNETCORE_ENVIRONMENT=Production` |
| **Web.Release.config** | `httpErrors` custom 404 execute URL | `UseStatusCodePages` / dedicated NotFound handling |

Connection strings and SMTP settings that today live only in gitignored `Web.config` move to **connection strings + mail sections** in appsettings (or environment variables) with the same redaction rules.

## EF Core 11 and SQL

- Replace EF 5 `HrContext`, `Repository`, and `UnitOfWork` with EF Core 11 equivalents.
- Use **Microsoft.Data.SqlClient** for ADO paths if any remain.
- **Schema policy:** Today, schema is applied via `Infrastructure/Database` and `HR.Web/Migrations` SQL scripts; the app sets `Database.SetInitializer<HrContext>(null)`. On .NET 11, document explicitly whether EF Core migrations, scripted SQL, or a hybrid runs at deploy/startup — align with existing `Docs/IIS_DEPLOYMENT_GUIDE.md` “SQL-only” expectations until a PR changes that policy.
- **Out of scope for net11 PRs:** adding `Encrypt=True` connection-string churn or post-quantum/hybrid KEX claims in migration docs. PQC verification PRs belong on **`main` after** `net11` lands.

## IIS and the .NET 11 Hosting Bundle

Production IIS must install the **[ASP.NET Core Hosting Bundle](https://learn.microsoft.com/aspnet/core/host-and-deploy/iis/hosting-bundle)** matching **.NET 11** (not only the .NET Framework 4.0 runtime).

| Topic | Framework today | .NET 11 target |
| --- | --- | --- |
| App pool | `.NET CLR v4.0` | **No managed CLR version** (“No Managed Code”) for the site using ANCM |
| Deploy artifact | `Sync-Publish.ps1` → `Publish\` Framework binaries | `dotnet publish` output + `web.config` generated for ANCM |
| HTTP ports | e.g. 5002 / dev 8081 in existing guides | **Unchanged in net11 PRs** unless a dedicated PR says otherwise |
| Docs | `Docs/IIS_DEPLOYMENT_GUIDE.md` (Framework) | Update in IIS/deploy PR for Hosting Bundle + ANCM |

Confirm nanosoft.africa (or target host) can install the **.NET 11 Hosting Bundle** before merging `net11` → `main`.

## Outbound TLS: `HttpClient` vs `ServicePointManager`

On **.NET Framework 4.0**, the app pins TLS 1.2 for legacy stacks:

- `Global.asax.cs` — `ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072`
- `LinkedInProfileImportService.EnsureModernTls()` — same flag

That flag affects **`HttpWebRequest` / `ServicePoint`** on Framework. It does **not** define TLS behavior for **`HttpClient`** on **.NET 11**.

| API | TLS on .NET 11 | Migration action |
| --- | --- | --- |
| **`HttpClient`** (default `SocketsHttpHandler`) | OS / Schannel via the sockets stack | Use for LinkedIn and all new outbound HTTP; **not** governed by `ServicePointManager` |
| **`HttpWebRequest`** | Legacy ServicePoint path | Remove usages; do not port the `3072` pin expecting HttpClient to follow it |
| **`SmtpClient`** (if briefly retained) | Different from HttpClient | Prefer **MailKit** in the SMTP migration PR |

**Do not** copy `ServicePointManager.SecurityProtocol |= 3072` into `Program.cs` as “HttpClient TLS policy.” Remove the Global.asax pin when startup moves to ASP.NET Core unless a rare remaining `HttpWebRequest` path still needs it (goal: remove `HttpWebRequest` entirely). PQC-focused work later verifies TLS 1.3 / hybrid to specific endpoints on **`main`** — not in net11 migration PR descriptions.

## LinkedIn, SMTP, and later PQC work

| Component | net11 migration | After `main` is on .NET 11 (PQC track) |
| --- | --- | --- |
| `LinkedInProfileImportService` | `IHttpClientFactory` + `HttpClient`; delete `EnsureModernTls()` | Integration tests document protocol to LinkedIn |
| `EmailService` / company SMTP | MailKit + appsettings | SMTP TLS verification on Windows |
| Hybrid KEX (e.g. X25519MLKEM768) | **Not in net11 PRs** | IIS/outbound chain audit |

## CI expectations (upcoming PRs)

- Runner: `windows-latest`
- `actions/setup-dotnet` with **11.x**
- Build `HR.sln`, run **NUnit** tests under `tests/HR.Web.Tests` targeting `net11.0`
- Keep Codacy or replace with build/test gate as decided in the tests/CI PR

## PR checklist (every migration PR)

- [ ] Base branch is **`net11`**
- [ ] No real secrets, gitignored `Web.config`, or production keys
- [ ] No HTTPS binding changes unless explicitly scoped
- [ ] No post-quantum / hybrid KEX documentation in net11-only changes
- [ ] Pagination and tenant scoping preserved where touching lists

## Related documents

- `Docs/IIS_DEPLOYMENT_GUIDE.md` — current Framework IIS steps (updated in a later net11 PR)
- `Infrastructure/Database/` — SQL bootstrap and incremental scripts
- Repository plan: migration PR sequence (`hire-pr0` … `hire-pr13`, then `net11` → `main`)

---

*Playbook version: PR 2 config templates (`Web.config.example`, `appsettings.Development.json`). Update as each migration PR lands.*