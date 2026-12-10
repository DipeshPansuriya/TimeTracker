# TimeTracker.App.UiSmoke

A small smoke test that builds and loads every window of the widget on a real WPF dispatcher
(STA thread) with seeded data, then closes it: MainWindow, SettingsWindow, SummaryWindow (Day,
Week, Month), EditActivityWindow (task and day mode), ReviewWindow, StartDayWindow,
SetupWizardWindow and NewTaskWindow.

**What it proves:** the XAML parses, styles and resources resolve, the code-behind survives its
first render, each window reaches `Loaded` with a non-empty size, and no exception escapes an
event handler.

**What it does not prove:** layout, colours, focus order, keyboard use, DPI scaling, the tray
icon, the global hotkey or any real workflow. It does not replace a human walkthrough
(issue #4 stays open until a person has used the screens).

Windows only. It runs in `.github/workflows/windows-smoke.yml`; the Linux CI job only compiles it.

    dotnet test tests/TimeTracker.App.UiSmoke -c Release
