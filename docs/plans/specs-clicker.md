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
- Trigger and Target.

Trigger (one of)

- Once: absolute DateTime. Marked done after it fires.
- Daily: TimeOnly plus a set of weekdays (empty set means every day).
- Interval: intervalMinutes, optional active window (from/to time of day).

Pure functions on the engine, unit-tested:

- NextDue(trigger, lastFired, now) -> DateTime? for each trigger type, including
  weekday roll-over, "already past today" for Daily, and Once returning null once fired.
- IsDue(action, now) used by the tick loop.

TargetSelector (durable control identity, serialised to JSON)

- Process: executable name (e.g. notepad.exe).
- Window: Name (title) with a match mode (Exact / Contains / Regex, because titles
  drift), plus ClassName.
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
   type / name.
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
resolves + clicks, updates LastResult, and advances NextDue (disabling Once actions
after they fire).

## GUI — WinForms, German UI strings

- Main window: grid of actions (Name, Trigger summary, Nächste Ausführung, Letztes
  Ergebnis, Aktiv). Buttons: Neu, Bearbeiten, Löschen, Aktiv/Inaktiv, Jetzt testen.
  A log panel shows recent fires and errors. A clear "läuft nur im Vordergrund" note.
- Action editor dialog: Name; trigger type selector (Einmalig / Täglich / Intervall) with
  the matching inputs (date+time picker; time picker + weekday checkboxes; interval
  spinner + optional active window); "Ziel wählen" button with captured-target summary and
  a "Test-Klick" button that resolves and clicks immediately for verification.

## Persistence

- JSON at %APPDATA%\ClickScheduler\actions.json, loaded on start, saved on every change.
- Serialisation lives in Core and is unit-tested (round-trip of every trigger and
  selector variant).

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

- NextDue / IsDue for Once, Daily (incl. weekday roll-over and past-time-today),
  and Interval (incl. active window bounds).
- Once actions disable after firing; Daily/Interval advance correctly.
- Selector and action JSON round-trip for every variant.
- Scheduler orchestration: a due action calls resolve then click exactly once and
  records the result; a "not found" resolve records failure without clicking.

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
  (single-file, self-contained) produces one .exe.
- Manual smoke test on Windows: open Notepad (or Calculator); in the app create an action
  targeting a known control (e.g. a toolbar or menu button) via "Ziel wählen"; use
  "Test-Klick" to confirm it resolves and clicks; then schedule it for one minute ahead
  (Once) and confirm it fires at the set time and records Success; restart Notepad and
  re-run to confirm re-location survives a target restart.

## Out of scope

Background/tray operation, autostart, Task Scheduler integration, non-click actions
(typing, double/right-click), and multi-step macros. The click type is fixed to a real
mouse click per the decision above; UIA-Invoke is not offered.
