# TimeTracker

A small Windows desktop widget for tracking your working day and the tasks inside it, with a
local MCP server so an AI assistant (for example Claude Desktop) can log and read your
activities. Everything stays on your machine, in an encrypted local database.

It is a WPF app on .NET 10 (`net10.0-windows`), not a web app: there is no web server, no
REST API, no login and no cloud service.

## What it does

- **Start the day, finish the day.** One question each morning (start time, pre-filled from your
  settings); "Complete day" closes it.
- **Track tasks.** Continue, start a new task or take a break from the widget. Each task has a
  title, optional customer and description, times and a status (NotStarted, InProgress,
  Completed, OnHold, Blocked, Cancelled).
- **Work-hours policy.** Half-day and full-day thresholds, working days and default start time
  are yours to set; the widget shows worked, required, overtime or shortfall.
- **Nudges and notifications.** A tray icon, an optional periodic "what are you working on?"
  prompt and threshold notifications.
- **Review and report.** Edit recorded activities, see week and month summaries, and export a
  period to CSV to hand to HR by hand. Free text in the CSV is neutralised against spreadsheet
  formula injection.
- **MCP tools for AI assistants** (stdio only): `get_current_context`, `get_day_summary`,
  `get_period_summary`, `list_activities`, `log_activity`, `start_activity`,
  `complete_current_activity`, `amend_activity`. There is deliberately no tool that submits
  anything anywhere; the most an assistant can do is prepare your local record.

## Where your data lives

`%LOCALAPPDATA%\TimeTracker\` holds `timetracker.db` (SQLCipher-encrypted), `db.key` (the
database key, wrapped by Windows DPAPI for your user) and `app.log`. Install, upgrade and
uninstall never touch it. See [SECURITY.md](SECURITY.md) for what this does and does not
protect against.

## Repository layout

| Path | What |
|---|---|
| `src/TimeTracker.Core` | Domain logic: work day, activities, policy, summaries, CSV export. No I/O. |
| `src/TimeTracker.Storage` | Encrypted SQLite (SQLCipher) repository and the DPAPI-wrapped key. Windows only. |
| `src/TimeTracker.App` | The WPF widget and tray icon (`TimeTracker.exe`). |
| `src/TimeTracker.Mcp` | The stdio MCP server (`TimeTracker.Mcp.exe`). |
| `tests/` | xUnit tests: `TimeTracker.Core.Tests` (run anywhere), `TimeTracker.Storage.Tests` (need Windows DPAPI). |
| `deploy/` | `publish.ps1`, `install.ps1`, `uninstall.ps1`, `make-icon.ps1`. |
| `prototype/` | Static HTML mock-up of the widget. |

## Build and test

Requires the .NET 10 SDK. The widget targets Windows; on macOS or Linux add
`-p:EnableWindowsTargeting=true` so it still compiles.

```bash
dotnet build TimeTracker.slnx -p:EnableWindowsTargeting=true
dotnet test tests/TimeTracker.Core.Tests -p:EnableWindowsTargeting=true
```

The Storage tests rely on Windows DPAPI and fail on non-Windows machines. CI
(`.github/workflows/ci.yml`) builds everything and runs the Core tests. A second workflow,
`.github/workflows/windows-smoke.yml`, runs on a Windows runner: Storage tests, a smoke test
that loads every window and drives Settings, Summary and Edit through UI Automation
(`tests/TimeTracker.App.UiSmoke`), and the installer and uninstaller end
to end on a clean profile. It shows the windows load and the installer works; it does not replace
a person trying the app.

## Install (Windows)

```powershell
.\deploy\publish.ps1                 # builds dist\app and dist\mcp (self-contained)
.\deploy\install.ps1 -RunAtStartup   # per-user install to %LOCALAPPDATA%\Programs\TimeTracker
```

The installer also registers the MCP server in Claude Desktop's
`claude_desktop_config.json` if Claude Desktop is present (it keeps a timestamped `.bak` copy of
the original first); restart Claude afterwards. Any other MCP client can be pointed at
`%LOCALAPPDATA%\Programs\TimeTracker\TimeTracker.Mcp.exe`. Remove everything with
`.\deploy\uninstall.ps1` (add `-DeleteMyData` to delete the database too).

## Code signing

The exes are unsigned by default, so Windows SmartScreen warns on first run (issue #5).
`deploy\publish.ps1` signs both exes only when you give it a certificate, and still succeeds
with a clear "Unsigned build" note when you do not. It uses `signtool` (Windows SDK, found on
PATH or under `Windows Kits`), SHA-256 with an RFC 3161 timestamp, then checks each result with
`Get-AuthenticodeSignature`. `install.ps1` only copies the exes, so signing at publish covers it.

Supply the certificate through environment variables (names only; values are never printed):

| Variable | Meaning |
| --- | --- |
| `TT_SIGN_CERT_PFX_BASE64` | The `.pfx` file, base64 encoded. |
| `TT_SIGN_CERT_PASSWORD` | The `.pfx` password (needed with the PFX variable). |
| `TT_SIGN_CERT_THUMBPRINT` | Instead of the two above: thumbprint of a cert already in your Windows certificate store. |
| `TT_SIGN_TIMESTAMP_URL` | Optional. Default `http://timestamp.digicert.com`. |

```powershell
[Convert]::ToBase64String([IO.File]::ReadAllBytes('code-signing.pfx')) | Set-Clipboard   # for the CI secret
.\deploy\publish.ps1                    # signs if a certificate is supplied, else unsigned
.\deploy\publish.ps1 -RequireSigning    # release builds: fail instead of shipping unsigned
```

The PFX is imported into the current user's store for the run (password passed as a
SecureString, never on a command line) and removed afterwards. For CI, add the repository
secrets `TT_SIGN_CERT_PFX_BASE64` and `TT_SIGN_CERT_PASSWORD`, and map them into the env of the
step that runs `publish.ps1` in a release-only workflow. Do not map them into the pull request
workflow: a PR could read them. The Windows smoke workflow stays unsigned on purpose.

## Configuration

There are no environment variables or config files to fill in. Working hours and preferences
are set in the widget's Settings window and stored in the encrypted database. The `.env.example`
files in the repo root are leftovers from an unrelated stack and are not read by this app.

## Contributing and security

See [CONTRIBUTING.md](CONTRIBUTING.md), [BRANCH_POLICY.md](BRANCH_POLICY.md) and
[CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md). Report vulnerabilities as described in
[SECURITY.md](SECURITY.md).

## License

No license file is present in this repository yet, so no license is granted. Add a `LICENSE`
file to choose one.
