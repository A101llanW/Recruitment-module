# HR Recruitment Module — .NET 11 migration playbook

This document is the working guide for moving **HR.sln** (`HR.Web`) from ASP.NET MVC 4 on **.NET Framework 4.0** to **ASP.NET Core MVC** on **.NET 11**. Follow it for every migration pull request until the integration branch merges to `main`.

## Integration branch policy

| Item | Value |
| --- | --- |
| Repository | [A101llanW/Recruitment-module](https://github.com/A101llanW/Recruitment-module) |
| Integration branch | `net11` (long-lived; created from `main`) |
| **PR base branch** | **`net11` only** — never open migration PRs against `main` |
| Merge to `main` | After the full migration on `net11` is verified **and** production hosting at nanosoft.africa is confirmed to run the **.NET 11 Hosting Bundle** |

Feature branches may use names like `cursor/*` or `feat/net11-*`. Local day-to-day work can stay on `main` until the single `net11` → `main` merge.

## Target stack (pins)

| Component | Target |
| --- | --- |
| TFM | `net11.0` |
| SDK | **11.0.1** (latest stable .NET 11 at plan time) |
| Web SDK | `Microsoft.NET.Sdk.Web` |
| ORM | **EF Core 11** |
| SQL client | **Microsoft.Data.SqlClient** |
| IIS | ASP.NET Core Module + **.NET 11 Hosting Bundle** on Windows |
| CI (planned) | `windows-latest`, `actions/setup-dotnet` with `dotnet-version: 11.x`, build `HR.sln` + tests |

Do **not** add `Encrypt=True` to connection strings in net11 migration PRs; that belongs to post-migration PQC/SQL hardening after `main` is on .NET 11.

## Current repository shape (pre-migration)

| Item | Detail |
| --- | --- |
| Solution | `HR.sln` — `HR.Web` monolith |
| Stack today | MVC 4, .NET Framework 4.0, Entity Framework 5, `packages.config` |
| CI today | Codacy analysis only |
| Outbound HTTP | `Microsoft.Net.Http` 2.2.29, `HttpWebRequest` in places (e.g. LinkedIn import) |
| SMTP | `System.Net.Mail.SmtpClient` |

## Monolith port strategy

The migration keeps a **single web project** (`HR.Web`), not a microservice split:

1. **Project system** — Convert `HR.Web.csproj` to SDK-style Web SDK; replace `packages.config` with `PackageReference` (including EF Core 11).
2. **Startup** — `Program.cs` + minimal hosting replaces `Global.asax.cs` (routing, filters, DI registration, tenant helpers, `SafeControllerFactory` equivalents).
3. **Data** — Port `HrContext`, `Repository`, `UnitOfWork`, and EF migrations to EF Core 11; document how startup migration policy relates to existing `Infrastructure/Setup` and `HR.Web/Scripts` SQL workflows.
4. **Controllers & views** — Incremental PRs: account/auth and shared chrome first, then remaining areas; preserve tenant scoping and pagination (~10 rows + “view more”).
5. **Outbound** — LinkedIn and other HTTPS via `IHttpClientFactory` / `HttpClient` only; email via **MailKit** or .NET 11 SMTP APIs.
6. **Tests & deploy** — NUnit test project on `net11.0`; Windows build workflow; update `Sync-Publish.ps1`, IIS deploy scripts, and `Docs/IIS_DEPLOYMENT_GUIDE.md` for `dotnet publish` + ANCM.

HTTP site bindings and HTTPS upgrades are **out of scope** for the net11 integration line; PQC/IIS HTTPS work follows after both apps are on `main` at net11 (see project audit `docs/pqc-readiness-audit.md` in the Post-Quantum Cryptography Migration Project store).

## Configuration: Web.config, gitignore, and cutover

### Today

- `HR.Web/Web.config` is **gitignored** (see repository root `.gitignore`) so local connection strings, `SystemEncryptionKey`, and SMTP secrets are not committed.
- **Tracked transforms:** `HR.Web/Web.Debug.config` and `HR.Web/Web.Release.config` apply XDT when building Debug/Release or when `tools/dev/Sync-Publish.ps1` prepares `Publish\Web.config`.

### Migration mapping (planned PRs)

| .NET Framework artifact | .NET 11 target | Notes |
| --- | --- | --- |
| `Web.config` (local, gitignored) | `appsettings.Development.json` (local, gitignored or user-specific) + `Web.config.example` | PR 2 adds example/skeleton without production secrets |
| `Web.Debug.config` transform | `appsettings.Development.json` + environment `Development` | `AppEnvironment`, customErrors, debug compilation parity |
| `Web.Release.config` transform | `appsettings.Production.json` + environment `Production` | Production customErrors, `ExternalBaseUrl`, encryption key **deployment-only** |
| `appSettings` / `AppConfig.cs` | `IConfiguration` + options classes | No hardcoded secrets in repo |
| `connectionStrings` / `HrContext` name | `ConnectionStrings:HrContext` (or documented name) in appsettings | EF Core 11 + `Microsoft.Data.SqlClient` |

Until appsettings cutover is complete, developers on Framework continue using gitignored `Web.config`; on `net11`, use `Web.config.example` and local appsettings files following the same **no secrets in git** rule.

**SystemEncryptionKey:** Required in deployed configuration for `EncryptionHelper` (credential blobs). Document per-environment provisioning; never commit real keys.

## TLS, HttpClient, and ServicePointManager

On **.NET Framework**, the app pins TLS 1.2 in `Global.asax.cs` and `LinkedInProfileImportService.EnsureModernTls()` via `ServicePointManager.SecurityProtocol |= 3072`. That affected **HttpWebRequest** / legacy `ServicePoint` behavior only.

On **.NET 11**, default **`HttpClient`** uses **`SocketsHttpHandler`**. It is **not** governed by `ServicePointManager.SecurityProtocol`. Porting the `|= 3072` pin to `Program.cs` does **not** set HttpClient TLS policy.

| API | On .NET 11 |
| --- | --- |
| `HttpClient` (default handler) | OS TLS stack via sockets; no ServicePointManager pin |
| `HttpWebRequest` | Legacy; remove usages during migration |
| `SmtpClient` | Differs from HttpClient; prefer **MailKit** in migration |

Migration PRs should **remove** `EnsureModernTls()` and the Global.asax TLS pin when outbound code uses HttpClient, not document them as controlling HttpClient on .NET 11. Post-quantum verification PRs (after `main` is on net11) document TLS 1.3/hybrid behavior to real endpoints; net11 PRs do **not** claim hybrid KEX (e.g. X25519MLKEM768) in app code.

## EF / database

- Move from **EF5** to **EF Core 11** with aligned entity configurations and a new migrations history.
- Use **Microsoft.Data.SqlClient** for SQL Server.
- Keep tenant/organization scoping in queries and services as today.
- Clarify in a later PR whether migrations run at startup, via CI, or via existing `Infrastructure/Setup` / `Apply-MigrationsSql.ps1` patterns (adapted for Core).

## IIS and hosting

Production and staging Windows servers need the **[.NET 11 Hosting Bundle](https://learn.microsoft.com/aspnet/core/host-and-deploy/iis/hosting-bundle)** so IIS can host the published ASP.NET Core app behind the ASP.NET Core Module (ANCM). `dotnet publish` output replaces copying `bin\Release` from classic MSBuild publish; deploy scripts will be updated in a dedicated migration PR.

## Migration PR sequence (checklist)

All items below merge into **`net11`** unless noted.

| # | Focus |
| --- | --- |
| 1 | This playbook (`Docs/migration-net11.md`) |
| 2 | `Web.config.example` + `appsettings.Development.json` skeleton |
| 3 | SDK Web `net11.0`, PackageReference, drop `Microsoft.Net.Http` |
| 4 | EF Core 11 data layer |
| 5 | `Program.cs`, routing, filters (no ServicePointManager pin for HttpClient) |
| 6–7 | Controllers/views (auth first, then remainder) |
| 8 | LinkedIn → `IHttpClientFactory`; delete `EnsureModernTls()` |
| 9 | MailKit / SMTP |
| 10 | Config cutover from Web.*.config transforms |
| 11 | Tests + Windows `build.yml` with setup-dotnet 11.x |
| 12 | IIS publish/deploy docs and scripts |
| 13 | Dev config hygiene (e.g. applicationhost redaction) |
| 14 | Cleanup (`packages.config`, Publish/ net11 binaries, green CI) |
| — | **Then:** merge `net11` → `main` after verification + Hosting Bundle on nanosoft.africa |

## Related planning

- Recruitment detail: Project store `plans/recruitment-net11.plan.md`
- Cross-repo sequencing: Project store `plans/dotnet11-then-pqc.plan.md`