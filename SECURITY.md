# Security Policy

TimeTracker is a Windows desktop time-tracking widget (WPF, .NET 10) with a local MCP server
for AI assistants. It has no web server, no accounts and no network client. This page describes
what is actually in the repository today.

## Reporting a vulnerability

Please do not open a public issue for a security problem.

1. Preferred: use GitHub's **Report a vulnerability** button on the repository's Security tab
   (private vulnerability reporting), if it is enabled for the repository.
2. Otherwise email `dipeshpansuriya@ymail.com` with the subject `[SECURITY] TimeTracker`.

Include what you found, steps to reproduce, the impact you see and, if you have one, a fix.
This is a small personal project: reports are handled on a best-effort basis, with no fixed
response time promised.

## Supported versions

Only the latest commit on `master` is supported. There are no tagged releases yet.

## How the app protects data

- **Local only.** Timesheet data lives in `%LOCALAPPDATA%\TimeTracker\timetracker.db`. Nothing is
  sent anywhere. There is no HRMS or cloud sync.
- **Encrypted at rest.** The database is SQLCipher (`SQLitePCLRaw.bundle_e_sqlcipher`). Its
  256-bit random key is generated on first run and stored in `db.key`, wrapped with Windows
  DPAPI at `CurrentUser` scope (`src/TimeTracker.Storage/DatabaseKey.cs`). If the key cannot be
  unwrapped the app fails loudly rather than creating a second key.
- **SQL.** All queries are parameterized.
- **MCP server.** `TimeTracker.Mcp.exe` speaks MCP over stdio only: no listener, no HTTP, no
  stored credentials. It has no tool that submits anything outward. Tool inputs are validated
  (dates, times, ids, status values) and free text is length-limited
  (title 200, customer 100, description 2000 characters; no control characters in title or
  customer).
- **CSV export.** Free-text cells that start with `=`, `+`, `-`, `@`, tab or CR are prefixed
  with a single quote so spreadsheets do not run them as formulas.

## Trust model and limits (read this)

- **Same Windows user = full access.** DPAPI ties the key to your Windows account. Any program
  running as you can read the database, start the MCP server, or replace the installed exes.
  A user passphrase would resist that but would lose all history if forgotten; this tool
  chooses convenience for a trust-based internal pilot. Do not use it on a shared or
  unlocked account.
- **MCP has no authentication.** Any process of the same Windows user can spawn it. Treat text
  an AI assistant writes through it as untrusted (it is length-limited and CSV-escaped, but it
  is still model-generated text).
- **Installed files are unsigned.** `deploy/install.ps1` copies the exes to
  `%LOCALAPPDATA%\Programs\TimeTracker` and sets an owner-only ACL on that folder, but the exes
  are not Authenticode-signed and there is no integrity manifest.
- **Known limitation: two processes, one database.** The widget and the MCP server are separate
  processes. Their in-process locks do not cover each other, so two writes at the same instant
  can allocate the same activity id and one can overwrite the other. First-run key creation is
  atomic, but activity writes are not yet transactional across processes. Fix tracked, not done.
- **Windows-only parts have smoke coverage only.** The Linux CI job builds the code and runs the
  Core tests. `.github/workflows/windows-smoke.yml` also runs on a clean Windows runner: the
  Storage (DPAPI) tests, the installer and uninstaller end to end, and a test that loads every
  window. That is a smoke test, not a security review, and not a replacement for a person using
  the app.

## Repository security controls

| Control | Status |
|---|---|
| CodeQL (C#) | `.github/workflows/codeql.yml`: on push and PR to `master`, plus weekly |
| Build and tests | `.github/workflows/ci.yml`: restore, build, Core tests; `contents: read` only, actions pinned by SHA |
| Dependabot | `.github/dependabot.yml`: NuGet and GitHub Actions, weekly |
| Secrets in git | `.gitignore` excludes `.env`, `*.db`, `db.key`, `*.log`; `.env.example` has no values |

Not in place: SonarCloud or SonarQube, required PR approvals, penetration tests, signed
releases. GitHub-side settings (branch protection, secret scanning, push protection, Dependabot
alerts) are configured in the repository settings, not in this repo, and are not asserted here.

## Out of scope

Attacks that need code execution as the same Windows user (see the trust model), physical
access to an unlocked machine, and issues in third-party dependencies with no fix available
(report those upstream).
