# Klick-Zeitplaner: a Windows app that clicks a chosen control at scheduled times

## Context

The user needs a Windows desktop application that fires timed actions. Each action
is defined by a time and a target: a control in any running Windows application,
picked interactively via a "Ziel wählen" button, that must be clicked when the
action's time arrives.

The core problem is Windows UI Automation: capturing a control the user points at,
storing a durable identity for it, and re-locating and clicking it later, possibly
after the target application has been restarted. Everything else (scheduling, GUI,
persistence) is straightforward around that core.

The repository is greenfield for this purpose. There is no existing Windows or .NET
code, no desktop toolchain, and the only sample app is an intentionally-broken Linux
Python web service that must not be reused. What is inherited is process, not code:
the plan -> GitHub issues -> per-issue TDD pipeline in PROCESS.md and the .claude/
kit. The dev container is Linux, so the app builds and runs on the Windows host; a
platform-neutral core builds and unit-tests inside the Linux container.

## Decisions (confirmed with the user)

- Stack: standalone C#/.NET WinForms application, native UI Automation via FlaUI.
- Scheduling: chosen per action. Once (specific date+time), Daily (time of day plus
  selectable weekdays), or Interval (every N minutes).
- Click type: always a real physical mouse click. Bring the target window to the
  foreground, move the cursor to the control, click via the OS input stack. UI
  Automation is used only to re-locate the control and obtain its clickable point.
- Operation: manual foreground only. The app must be open for triggers to fire. No
  system tray, no Windows autostart, no Task Scheduler integration.

## Target framework and dependencies

- net8.0-windows for the app; net8.0 for the core and tests.
- FlaUI (FlaUI.Core + FlaUI.UIA3) for element capture, re-location, clickable
  points, and physical clicking.
- Win32 P/Invoke for the pieces FlaUI does not cover cleanly: a low-level keyboard
  hook (WH_KEYBOARD_LL) to confirm capture with a hotkey while the app is hidden,
  and SetForegroundWindow / cursor save-restore around the click.
- System.Text.Json for persistence. xUnit for tests.

## Project layout

ClickScheduler.sln
src/ClickScheduler.Core/ net8.0 pure domain: models, selector,
schedule engine, persistence, interfaces
src/ClickScheduler.App/ net8.0-windows WinForms GUI + FlaUI/Win32 adapters
tests/ClickScheduler.Core.Tests/ net8.0 xUnit, runs in the Linux container
The split is deliberate: all logic that can be tested without a live desktop lives in
Core and is red/green testable in the container. App holds only the thin,
manually-verified adapters (capture overlay, UIA resolution, physical click, WinForms).
App sets EnableWindowsTargeting=true so it compiles in the Linux container even
though it only runs on Windows.

## Core domain model (ClickScheduler.Core)

ScheduledAction

- Id (guid), Name, Enabled, LastResult (timestamp + Success/Failure + message).
- LastFired (nullable timestamp of the last attempt, success or failure; the input to
  NextDue) and, for Once, Fired (bool). Both are persisted on every fire so a restart
  or crash between firing and saving does not refire a completed action.
- Trigger and Target.

Trigger (one of)

- Once: absolute DateTime. Marked done after it fires, or without firing if its
  time is already past on launch (see catch-up policy below).
- Daily: TimeOnly plus a set of weekdays (empty set means every day). The editor offers
  an explicit "every day" choice rather than inferring it from an empty selection, so
  "every day" and "none selected" are not conflated.
- Interval: intervalMinutes, optional active window (from/to time of day). The first
  fire is one interval after the action is enabled (lastFired null means now +
  intervalMinutes, not immediate). An active window whose `to` is earlier than its
  `from` crosses midnight (e.g. 22:00 to 02:00) and is treated as one contiguous
  window.

All times are local (the machine timezone). Across a DST spring-forward, a Daily time
that does not exist that day shifts forward to the next valid instant; across fall-back
it fires once, not twice.

Catch-up policy: only occurrences the running app observes fire. Occurrences missed
while the app was closed are skipped, not replayed. On launch each action is primed
against the current time: a past Once is marked Fired with LastResult "expired, not
fired" (distinct from a real fire, so the grid shows why it never ran), and Daily/Interval
have lastFired fast-forwarded so NextDue is their next future occurrence. The same
priming applies whenever the gap between two ticks far exceeds the tick interval (system
sleep/resume or a wall-clock jump): the loop re-primes rather than replaying, and in all
cases an action fires at most once per tick regardless of how stale NextDue is. There is
no burst of missed fires on startup or resume.

Pure functions on the engine, unit-tested:

- NextDue(trigger, lastFired, now) -> DateTime? : the first occurrence strictly after
  lastFired, covering weekday roll-over, "already past today" for Daily, the first
  Interval fire (lastFired null gives now + intervalMinutes), and Once returning null
  once Fired.
- IsDue(action, now) used by the tick loop: NextDue is non-null and at or before now.
  The skip-missed policy is realised by launch-time priming (above), not by IsDue firing
  stale occurrences.

TargetSelector (durable control identity, serialised to JSON)

- Process: executable name (e.g. notepad.exe).
- Window: Name (title) with a match mode (Exact / Contains / Regex, because titles
  drift), plus ClassName. A Regex pattern is validated when captured or edited and
  rejected there if invalid; at resolve time a pattern failure or timeout degrades to
  "not found" rather than throwing inside the tick loop.
- Element: AutomationId, Name, ControlType, ClassName.
- Ancestry fallback: ordered list of (ControlType, child-index) from window to target.
- Cached fallback: last-known BoundingRectangle and clickable point relative to the
  window, used only when property and ancestry resolution both fail.

Core defines interfaces the app implements, so the engine stays testable:
ITargetResolver (selector -> screen point or "not found") and IClicker
(click a screen point). The tick/scheduler orchestration in Core depends only on
these interfaces, with fakes in the test project.

## Capture flow ("Ziel wählen") — App

1. User clicks "Ziel wählen" in the action editor. The app hides its own windows and
   enters capture mode.
2. A borderless top-most translucent overlay tracks the cursor (timer poll of cursor
   position + AutomationElement.FromPoint) and draws a highlight rectangle around the
   element currently under the cursor, plus a small caption showing process / control
   type / name. The overlay must not resolve itself: it is made click-through and
   ignored by hit-testing (WS_EX_TRANSPARENT | WS_EX_LAYERED) and its own HWND is
   excluded from FromPoint, so the resolved element is the control beneath the overlay,
   not the overlay.
3. The user confirms with a hotkey (F2) captured by the low-level keyboard hook, not by
   clicking, so confirmation does not activate the target control. Esc cancels.
4. On confirm, build a TargetSelector from the element and its ancestor chain up to
   its top-level window, restore the app window, and show a target summary in the editor.

## Trigger and click flow — App implementing Core interfaces

Resolution (ITargetResolver):

1. Find a running process by executable name; enumerate its top-level windows (fall
   back to all top-level windows) and match on window Name (per match mode) + ClassName.
2. Within the window, resolve the element: AutomationId first, then
   Name+ControlType+ClassName, then the ancestry (ControlType, index) path.
3. Obtain the clickable point (GetClickablePoint, else centre of BoundingRectangle).
4. If nothing resolves, return "not found" with a reason.

Click (IClicker, always physical):

1. SetForegroundWindow on the resolved top-level window (use the standard
   attach-thread-input / AllowSetForegroundWindow work-around for foreground restrictions).
2. Save current cursor position, move to the clickable point, left-click via the OS
   input stack, restore the cursor.
3. Record Success or Failure (with reason) in the action's LastResult and the log panel.

Scheduling loop: a single 1 Hz timer evaluates each enabled action via IsDue; on due it
resolves + clicks, updates LastResult and LastFired, and advances NextDue (marking Once
Fired after it fires). A single-flight guard stops the timer re-entering while a click is
in progress: a physical click can outlast the tick interval, and a tick arriving before
the previous one finishes is skipped. Actions due in the same tick fire sequentially,
ordered by NextDue then Id. Firing advances the schedule on every attempt, success or
failure: a failed resolve or click records Failure in LastResult and moves to the next
occurrence. It does not retry the same occurrence. Interval arithmetic uses a monotonic
clock so it is unaffected by wall-clock adjustments; Once and Daily target wall-clock
times.

## GUI — WinForms, German UI strings

- Main window: grid of actions (Name, Trigger summary, Nächste Ausführung, Letztes
  Ergebnis, Aktiv). Buttons: Neu, Bearbeiten, Löschen, Aktiv/Inaktiv, Jetzt testen.
  A log panel shows recent fires and errors. A clear "läuft nur im Vordergrund" note.
- Action editor dialog: Name; trigger type selector (Einmalig / Täglich / Intervall) with
  the matching inputs (date+time picker; time picker + weekday checkboxes with an explicit
  "täglich" every-day option; interval spinner + optional active window); "Ziel wählen"
  button with captured-target summary and
  a "Test-Klick" button that resolves and clicks immediately for verification.

## Persistence

- JSON at %APPDATA%\ClickScheduler\actions.json, loaded on start. Saved on every change,
  where a change includes runtime state (fire outcomes, launch/resume priming), not only
  user edits, so LastFired/Fired/LastResult survive a restart.
- Writes are atomic (write a temp file, then rename over actions.json). A save can now
  occur as often as once per second, so a crash mid-write must not corrupt the file and
  lose every action.
- Serialisation lives in Core and is unit-tested (round-trip of every trigger and
  selector variant, including post-fire state).

## Key risks and mitigations

- Durable re-location. Controls often lack a stable AutomationId, and Name can be
  localised or dynamic. Mitigation: the multi-property + ancestry + cached-rect selector
  above, the window title match modes, and a visible resolve preview in the editor so the
  user sees immediately whether a target still resolves and can re-capture if not.
- Foreground click side effects. A physical click moves the real cursor and steals focus;
  this is inherent to the chosen click type. Mitigation: save/restore cursor, document the
  behaviour in-app, and keep the click sequence as short as possible.
- Foreground restrictions. SetForegroundWindow is limited by Windows; use the
  attach-thread-input work-around and surface a clear failure if the window cannot be
  raised.

## Testing strategy and fit with PROCESS.md

Core is fully red/green testable in the Linux container with xUnit and fakes for
ITargetResolver / IClicker:

- NextDue / IsDue for Once, Daily (incl. weekday roll-over, past-time-today, and a DST
  spring-forward non-existent time), and Interval (incl. first fire when lastFired is
  null, active window bounds, and a midnight-crossing active window).
- Catch-up: on launch a past Once is marked Fired (expired) without firing, and
  Daily/Interval roll NextDue forward to the next future occurrence rather than replaying
  missed ones; an action whose NextDue is far in the past (sleep/resume or clock jump)
  fires at most once, not once per missed occurrence.
- Once actions are marked Fired after firing; Daily/Interval advance correctly.
- Failure handling: a failed resolve or click records Failure and advances NextDue
  without retrying the same occurrence.
- Selector and action JSON round-trip for every variant, including post-fire state
  (LastFired, Fired, LastResult).
- Scheduler orchestration: a due action calls resolve then click exactly once and
  records the result; a "not found" resolve records failure without clicking; a tick
  arriving while a click is in progress is skipped (single-flight).

The FlaUI capture/resolve/click adapters and the WinForms UI are verified manually on the
Windows host (see below), since they need a live desktop.

Proposed epic + issue breakdown for the Proceed <issue> pipeline:

1. Solution scaffold: three projects, TFMs, CI-in-container dotnet test for Core.
2. Trigger engine (NextDue / IsDue) — pure, TDD.
3. Selector + action model and JSON persistence — pure, TDD.
4. Scheduler orchestration against ITargetResolver / IClicker with fakes — TDD.
5. FlaUI resolver + physical clicker adapters — manual verification.
6. Capture overlay + hotkey confirm — manual verification.
7. WinForms main window + action editor wiring it all together — manual verification.

## Verification (end to end)

- Container: dotnet test runs ClickScheduler.Core.Tests green (engine, persistence,
  scheduler orchestration).
- Windows host build: dotnet publish src/ClickScheduler.App -r win-x64 -c Release
  (single-file, self-contained) produces one .exe. Smoke-test the published .exe itself,
  not just dotnet run, as part of the scaffold: FlaUI.UIA3 COM interop can behave
  differently under single-file packaging, and surfacing that early avoids a late
  packaging surprise.
- Manual smoke test on Windows: open Notepad (or Calculator); in the app create an action
  targeting a known control (e.g. a toolbar or menu button) via "Ziel wählen"; use
  "Test-Klick" to confirm it resolves and clicks; then schedule it for one minute ahead
  (Once) and confirm it fires at the set time and records Success; restart Notepad and
  re-run to confirm re-location survives a target restart.

## Out of scope

Background/tray operation, autostart, Task Scheduler integration, non-click actions
(typing, double/right-click), and multi-step macros. The click type is fixed to a real
mouse click per the decision above; UIA-Invoke is not offered.
