---
name: tech-debt-audit
description: Analyse the codebase for code smells and technical debt, then write a prioritised report. Runs the analysis in a separate context via a subagent so the main session stays clean. Use when asked to audit for tech debt, find code smells, assess code health, or spot refactoring opportunities.
allowed-tools: Agent, Read, Bash(git log:*), Bash(git ls-files:*), Bash(mkdir:*), Bash(date:*), Write
---

# Technical Debt Audit

Survey the codebase for smells and technical debt, then produce a ranked report the team can act on. The analysis reads many files, so it MUST run in a separate context.

## How to run

1. Establish the target date once, in the main context: `date +%F`. Pass it to the subagent so the report filename is stable (subagent contexts cannot call `date` reliably).

2. Dispatch the whole audit to a subagent with the Agent tool (`subagent_type: general-purpose`). This is the point of the skill: the file reading and grepping happen in the subagent's context, and only the finished report path plus a short summary return to the main session. Do NOT perform the file-by-file analysis inline.

3. Give the subagent the instructions below verbatim (adjust scope only if the user named a specific directory or set of files). Tell it the target date and the report path `docs/tech-debt/<date>.md`.

4. When the subagent returns, relay its summary and the report path. Do not paste the whole report into the main context; the user can open the file.

For a large codebase (roughly 300+ source files), split the work: launch several subagents in one message, each scoped to a top-level directory, then a final subagent to merge their findings into one report. Each still runs in its own context.

## Subagent instructions

You are auditing this codebase for code smells and technical debt. This is a read-only analysis: do not modify any source file. Produce one report at `docs/tech-debt/<date>.md`.

### Scope the survey first

- List tracked source files: `git ls-files`. Ignore vendored, generated, and dependency directories.
- Find change hotspots so complexity can be weighed against churn: `git log --since='12 months ago' --name-only --pretty=format:` then count the most-touched files. A file that is both complex and frequently changed is the highest-value debt.
- Read the densest and most-churned files in full; sample the rest.

### What to look for

Assess each category and record concrete instances with `file:line`:

- Duplication: copy-pasted logic, parallel implementations that should share code.
- Oversized units: long functions, god objects, files doing too many jobs, deep nesting.
- Dead code: unused exports, unreachable branches, commented-out blocks, obsolete feature flags.
- Weak boundaries: tight coupling, circular dependencies, leaky abstractions, layering violations.
- Naming and clarity: misleading names, inconsistent conventions, magic numbers and strings.
- Error handling: swallowed exceptions, missing validation at boundaries, inconsistent failure modes.
- Test gaps: untested critical paths, tests asserting implementation detail, flaky or skipped tests.
- Comment and doc smells (per this repo's CLAUDE.md): narrative comments describing the journey, apologetic hedging, GitHub issue IDs in source, stale or undated TODOs.
- Dependency and config risk: outdated or duplicated dependencies, pinned-but-vulnerable versions, config drift.
- Consistency: patterns that diverge from the conventions already established elsewhere in the repo.

### Rank findings

Score each finding by impact (how much it slows change or risks bugs) and by effort to fix. Order the report by impact first. Prefer a short list of well-evidenced, high-impact findings over an exhaustive dump.

### Report format

Write `docs/tech-debt/<date>.md` (create the directory first with `mkdir -p docs/tech-debt`):

```markdown
# Technical debt audit: <date>

## Summary

One paragraph: overall health, the dominant theme, the two or three things worth doing first.

## Findings

### [Impact: High|Medium|Low] <finding title>

What the smell is and why it matters. Concrete evidence as `file:line` references.
Suggested remediation and rough effort (small, medium, large).

### ...

## Hotspots

Files that are both complex and frequently changed, with churn counts.

## Metrics

Files surveyed, largest files, most-churned files, test-coverage observations if available.
```

Follow this repo's writing conventions: UK English, invariants over narrative, no emojis, no em-dashes, no bold in the Summary, professional tone. State findings plainly; do not hedge.

If a category has no findings, omit it rather than padding. If the codebase is healthy, say so directly.
