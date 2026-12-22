# TimeTracker.App.UiSmoke

A small smoke test that builds and loads every window of the widget on a real WPF dispatcher
(STA thread) with seeded data, then closes it: MainWindow, SettingsWindow, SummaryWindow (Day,
Week, Month), EditActivityWindow (task and day mode), ReviewWindow, StartDayWindow,
SetupWizardWindow and NewTaskWindow.

**What it proves:** the XAML parses, styles and resources resolve, the code-behind survives its
first render, each window reaches `Loaded` with a non-empty size, and no exception escapes an
event handler.

**Interaction checks (issue #4, automated part).** `WindowInteractionTests` also drive the windows
through WPF UI Automation (find a control by name, invoke a button, select a radio button, set a
text box value; no synthetic keystrokes or mouse input) and assert the result:

- Settings: saved values shown, reminder option selected, Reset to defaults, Save stores a changed
  reminder, an invalid half/full day shows the error and stays open.
- Summary: Day, Week and Month each show a heading and headline figures (plus the task list on Day
  and the day list on Week/Month); Previous, Today and Next move through time.
- Edit activity: finished task, running task and the day (Time In/Out) mode show the right fields;
  a bad time is rejected, a corrected one saves.
- Start-of-day prompt: Office, Home and Client can be chosen.
- `PromptLogicTests`: the hourly nudge is due once per interval, answering resets it, "Never"
  silences it; the client-visit location note is asked only after a client morning followed by an
  office arrival after 13:00, and only once.

**Screenshots and pop-ups.** `WalkthroughTests` photographs Settings, Summary (day, week, month)
and Edit (finished, running, day), and opens the hourly nudge and location-note message boxes by
calling the private `App` methods the timer calls, answering them through UI Automation; for the
location note it also types and saves a note, puts one off and declines one. CI uploads
the pictures and `observations.txt` as the `ui-screenshots` artifact. Demo data only.

**Still manual:** the 30-second timer that raises the pop-ups, how they look on a real desktop
(on top, focus, sound), colours and layout on other screens, focus order, keyboard use, DPI, the
tray icon, the global hotkey and a real working day.

**What it does not prove:** layout, colours, focus order, keyboard use, DPI scaling, the tray
icon, the global hotkey or any real workflow. It does not replace a human walkthrough
(issue #4 stays open until a person has used the screens).

Windows only. It runs in `.github/workflows/windows-smoke.yml`; the Linux CI job only compiles it.

    dotnet test tests/TimeTracker.App.UiSmoke -c Release
