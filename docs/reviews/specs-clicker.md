# Review: Design - Klick-Zeitplaner (docs/plans/specs-clicker.md)

## Summary

This is a strong, well-scoped design. The Core/App split is the right call: it isolates all logic that can be red/green tested in the Linux container from the thin, manually-verified Windows adapters, which fits PROCESS.md cleanly. The durable-selector strategy (multi-property, ancestry, cached-rect) and the physical-click decision are sound and their risks are named honestly. The gaps worth resolving before implementation are behavioural rather than architectural: the scheduler under-specifies what happens across app-closed periods, on repeated failures, and when ticks overlap; the capture overlay has a well-known hit-testing pitfall that is not addressed; and the domain model as listed lacks the fields the scheduler needs to be correct across restarts. None of these require restructuring the design, but each needs a decision and a test before the corresponding issue is picked up.

## Findings

### Major: Capture overlay will resolve itself under the cursor

The overlay is described as "borderless top-most translucent" and tracks the element under the cursor via `AutomationElement.FromPoint`. A top-most window sitting under the cursor is exactly what `FromPoint` and hit-testing will return, so without mitigation the capture will select the overlay, not the control beneath it. The spec does not state how the overlay is excluded from hit-testing.

Resolve in the design: mark the overlay click-through (`WS_EX_TRANSPARENT | WS_EX_LAYERED`), or exclude its own HWND when resolving `FromPoint`, and add this to the manual verification checklist for the capture issue.

Location: Capture flow, steps 2 and 4.

### Major: Behaviour across app-closed periods is undefined

Operation is manual-foreground-only, so the app is routinely closed at times when actions are due. `NextDue` returning a time in the past means `IsDue` is immediately true on next launch, so the design implies late catch-up firing, but this is never stated and the consequences differ by trigger:

- Once whose time passed while closed: fire late on next open, or skip? → skip
- Daily/Interval that missed one or many occurrences while closed: fire once on open, or replay each missed occurrence? → skip (we only worry about that when the app is open)

Without an explicit rule, an Interval action left closed overnight could fire in a burst on launch. Decide the policy (recommend: fire at most once on catch-up per action, using `now` as the effective fire time) and cover it in the `NextDue`/`IsDue` tests.

Location: Scheduling loop; Trigger engine tests.

### Major: Domain model omits the state the scheduler depends on

`NextDue(trigger, lastFired, now)` needs `lastFired`, and Once needs a durable "done" marker, but `ScheduledAction` as listed carries only `LastResult` (timestamp + Success/Failure + message). Two problems follow:

- If `LastResult.timestamp` doubles as `lastFired`, a failed fire still advances the schedule, which is defensible, but it conflates "when we last attempted" with "the outcome" and makes the Once-done state implicit. Restart durability then hinges on persisting `LastResult` on every fire, which is not called out.
- Once is said to be "marked done after it fires" but there is no explicit `Fired`/`Done` field in the model, so the done state is not obviously serialised. A crash between firing and saving would refire a Once action.

Add explicit `LastFired` and (for Once) a `Fired` flag to the model, persist them on every fire, and extend the JSON round-trip tests to cover post-fire state, not just configuration.

Location: Core domain model; Persistence.

### Major: Repeated-failure and tick re-entrancy behaviour is unspecified

Two concurrency/robustness questions the 1 Hz loop raises:

- On a failed resolve or click, does `NextDue` still advance? If not, `IsDue` stays true and the action retries every second, hammering the target. The design should advance on attempt (success or failure) and record the failure, or define an explicit backoff.
- A physical click raises a window, moves the cursor, and may block on foreground restrictions. If it runs longer than the tick interval, the timer must not re-enter, and multiple actions due in the same tick need a defined order and must run sequentially. State a single-flight guard and ordering rule.

Location: Scheduling loop; Click flow.

### Minor: Interval first-fire and midnight-crossing active window need explicit tests

`NextDue` for Interval is listed without two edge cases: the first fire when `lastFired` is null (fire now, or now + N?), and an active window whose `to` is earlier than its `from` (e.g. 22:00 to 02:00) crossing midnight. Both are easy to get wrong. Name them in the Interval test list.

Location: Testing strategy, `NextDue`/`IsDue`.

### Minor: DST and timezone handling for Once and Daily

Once is an absolute `DateTime` and Daily is a `TimeOnly`; neither states local-vs-UTC or DST behaviour. A Daily time that does not exist on a spring-forward day, or is repeated on fall-back, needs a defined resolution. Decide local-time semantics explicitly and add a note.

Location: Trigger definitions.

### Minor: Regex window-title match mode needs input validation

The `Regex` match mode compiles a user-supplied pattern at resolve time. An invalid pattern or a catastrophic-backtracking pattern would throw or hang inside the tick loop. Validate the pattern when the target is captured/edited and surface errors there, and wrap resolve-time matching so a bad pattern degrades to "not found" rather than crashing the loop.

Location: TargetSelector, Window match mode.

### Note: Ancestry fallback child-index is the most fragile locator

The `(ControlType, child-index)` ancestry path breaks when sibling order shifts (dynamic toolbars, inserted panels). This is inherent to the fallback and acceptable as a last resort, but the editor's resolve preview (already planned) is what makes it tolerable. Keep the preview in the same issue as the resolver so fragility is visible to the user immediately.

Location: TargetSelector, Ancestry fallback.

### Note: Single-file self-contained publish with UIA3 COM interop

`FlaUI.UIA3` uses COM interop. Single-file, self-contained publishing has historically needed care with native/COM assets. Worth an early smoke test of the published `.exe` (not just `dotnet run`) so any packaging issue surfaces in the scaffold issue rather than at the end.

Location: Verification, Windows host build.

## Verification

- Tests: not run (design review of a plan document; no code or tests in scope).
- APL semantics: not applicable (target stack is C#/.NET).

## Recommendation

Approve with minor changes. The architecture, scoping, and testing approach are sound and ready to drive the issue pipeline. Before the scheduler and capture issues are picked up, resolve the four Major findings (overlay hit-testing, app-closed catch-up policy, model fields for `LastFired`/`Fired` with persistence, and failure/re-entrancy behaviour) by folding the decisions into the relevant issues and their Core tests. The Minor and Note items can be handled within their issues.

---

# Re-review: revised plan (2026-07-08)

## Summary

The revised plan resolves all four Major findings and both Minor findings from the first cycle. The capture overlay is now click-through and excludes its own HWND; the catch-up policy is explicit (skip missed, prime on launch) and matches the confirmed decision; the model gains `LastFired` and Once `Fired` with persistence; and the scheduling loop specifies single-flight, sequential ordering, and advance-on-attempt with no retry. Local-time semantics, DST behaviour, the Interval first-fire and midnight-crossing cases, and Regex validation are all present, with matching Core tests named. One new gap emerges from the catch-up wording itself: launch-time priming defends against the app being closed, but not against the app staying open across a system sleep or a wall-clock jump, which reintroduces the burst the policy is meant to prevent. Two smaller items round it out. The plan is close to ready.

## Findings

### Major: Catch-up priming does not cover sleep/resume or clock jumps

The catch-up policy primes each action against the current time on launch, which correctly prevents a startup burst. But priming runs only at launch, and the tick loop advances `NextDue` by one occurrence per tick. If the app stays open across a laptop sleep/hibernate, or the wall clock jumps forward (NTP correction, manual change, DST-unaware arithmetic), the next tick sees a `NextDue` hours in the past and, for an Interval action, fires once per tick and re-advances by one interval until it catches up: a burst of clicks over several seconds. This is exactly the behaviour the skip-missed decision was made to avoid, so the policy should hold whether the gap came from the app being closed or from the running app being suspended.

Resolve in the design: detect a large gap between consecutive ticks (elapsed since last tick far exceeds the tick interval) and re-prime rather than replay, or cap catch-up to at most one fire per action per tick regardless of how stale `NextDue` is. Consider evaluating the loop against a monotonic clock for interval arithmetic while keeping wall-clock for Once/Daily wall-time targets. Add a Core test: an action whose `NextDue` is far in the past fires at most once, not once per missed occurrence.

Location: Scheduling loop; Catch-up policy.

### Minor: Persistence section understates when saves happen and lacks a torn-write guard

The model now persists `LastFired`/`Fired` on every fire, but the Persistence section still reads only "saved on every change" and the round-trip test covers just "every trigger and selector variant". Two consequences: the section should state that runtime state changes (fire outcomes, launch priming), not only user edits, are persisted; and since a save can now occur as often as once per second, `actions.json` should be written atomically (temp file plus rename) so a crash mid-write cannot corrupt the file and lose every action. Extend the round-trip test to cover post-fire state, which the testing section already lists, and note the atomic-write requirement here.

Location: Persistence.

### Note: Empty weekday set meaning "every day" is a UI footgun

Daily with an empty weekday set means every day. In the editor, a user who unchecks all weekdays may expect "never" (a disabled action), not "every day". The invariant is fine for the model; the editor should make "every day" an explicit choice (for example a default-checked "täglich" option) rather than inferring it from an empty selection, so the two intents are not conflated.

Location: GUI, action editor; Trigger definitions.

### Note: Skipped Once actions should be visible, not silently marked done

Under the skip-missed decision, a Once whose time passed while the app was closed is marked `Fired` without firing. From the grid this is indistinguishable from a Once that actually fired. Record a distinct `LastResult` for this case (for example "expired, not fired") so the user can see why a scheduled action never ran, rather than assuming it succeeded.

Location: Catch-up policy; GUI, Letztes Ergebnis column.

## Verification

- Tests: not run (design review of a plan document; no code or tests in scope).
- APL semantics: not applicable (target stack is C#/.NET).

## Recommendation

Approve with minor changes. The four Major findings from the first cycle are resolved and the plan is ready to drive the pipeline. Fold the sleep/resume catch-up clamp into the scheduler issue and its Core tests before that issue is picked up; the Minor and Note items can be handled within the persistence and GUI issues.
