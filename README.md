# Course Registration & Course Waitlist - Prototype

A small .NET 8 solution for the Course Waitlist assessment. It intentionally contains a service layer, in-memory repository, domain models, and focused xUnit tests. No frontend or database is included.

## Prerequisites
- .NET 8 SDK

## Run
```bash
dotnet restore
dotnet test
dotnet run --project src/CourseRegistration.Cli
```

## Design decisions
- Scope is one course offering at a time.
- A learner must satisfy the offering's required prerequisite course(s).
- An eligible learner enrolls immediately if capacity is available; otherwise they join the waitlist once.
- Duplicate requests are idempotent: an already-enrolled or already-waitlisted learner is not added again.
- On drop, the earliest *currently eligible* waitlisted learner is promoted. Ineligible learners are skipped and remain waiting.
- Enrollment and waitlist state are held in memory and are lost when the process exits.
- A single in-process lock protects state transitions in this starter. A production database implementation should use a transaction and suitable row/record locking or optimistic concurrency.

## Project layout
- `src/CourseRegistration`: domain models, repository, eligibility and enrollment service.
- `src/CourseRegistration.Cli`: runnable demonstration.
- `tests/CourseRegistration.Tests`: xUnit tests for the required scenarios.

## Assessment deliverables to complete
1. Keep a record of prompts and AI suggestions accepted/edited/rejected.
2. Add verification evidence for AI-assisted changes.
3. Expand tests if you change assumptions or persistence.
4. Document limitations and commands used.
