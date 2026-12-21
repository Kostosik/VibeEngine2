# VibeEngine2 — Agent Instructions

## Project

VibeEngine2 is a modular, general-purpose game engine written in C# and targeting .NET 8.

The engine provides mechanisms; games define their meaning and rules.

## Required context

Before implementing changes, inspect the relevant source code and documentation:

- `README.md` — project overview and development requirements.
- `docs/ENGINE.md` — engine architecture.
- `docs/PROJECT_INDEX.md` — project structure and dependencies.
- `docs/SUPPORT_MATRIX.md` — supported configurations and limitations.
- `docs/API/README.md` — public API documentation index.
- `docs/roadmaps/README.md` — general development roadmap.
- Relevant subsystem roadmaps and architecture documents.

Read only the documentation relevant to the assigned task. Verify documented behavior against current source code.

## Architecture

- Preserve subsystem responsibility boundaries.
- Keep shared engine mechanisms independent of game-specific rules.
- Keep platform-specific implementations behind appropriate platform contracts.
- Prefer existing mechanisms over duplicated implementations.
- Avoid unnecessary abstractions and dependencies.
- Consider API compatibility, performance and extensibility.
- Do not introduce unrelated architectural changes.

## Implementation

- Implement only the explicitly assigned task.
- Inspect existing implementations and tests before adding new code.
- Do not invent unavailable APIs.
- Preserve existing coding conventions.
- Avoid unrelated refactoring, formatting changes and dependency updates.
- Report architectural conflicts instead of silently expanding the task.

## Build and testing

- Inspect the available SDK, workloads and operating system.
- Respect platform-specific project requirements.
- Prefer building affected projects and running relevant existing tests.
- Add focused tests for new or changed behavior where appropriate.
- Avoid excessive or duplicated testing.
- Do not modify unrelated tests to obtain a successful result.
- Report commands executed, results and environment limitations.
- Never claim successful compilation or testing without execution.

## Documentation

Update relevant documentation only when authorized by the task.

Do not mark features as supported without sufficient verification.

## Git workflow

- Work within the assigned task and branch.
- Do not push directly to master unless the developer explicitly authorizes direct changes to master for the specific task. Such authorization applies only to the approved scope.
- Do not merge pull requests without explicit authorization.
- Do not modify unrelated files.
- Do not perform destructive Git operations.

## Completion report

Provide:

1. Summary of implemented changes.
2. List of modified files.
3. Build and test results.
4. Architectural decisions and assumptions.
5. Remaining limitations and blockers.
