# Design Specification

## Service boundary
`EnrollmentService` owns enrollment, drop, and waitlist promotion for one course offering. It delegates storage to `IRegistrationRepository`.

## Data model
- `CourseOffering`: course identity, capacity, required prerequisite course IDs.
- `Learner`: learner identity and completed course IDs.
- `Enrollment`: offering/learner association and active/dropped status.
- `WaitlistEntry`: offering/learner association, monotonically increasing position, status and creation time.

## Invariants
1. Active enrollments for an offering never exceed its capacity.
2. A learner has at most one active enrollment or waiting entry per offering.
3. Only learners who satisfy all required prerequisites can enroll or join the waitlist.
4. Promotion selects the lowest-position waiting entry whose learner currently satisfies prerequisites.
5. A promoted waitlist entry is no longer waiting and gets an active enrollment.

## Results and validation
- `Enroll` returns `Enrolled`, `Waitlisted`, `AlreadyEnrolled`, `AlreadyWaitlisted`, `Ineligible`, `OfferingNotFound`, `LearnerNotFound` or `InvalidRequest`.
- `Drop` returns `Dropped` (with `PromotedLearnerId` and `PromotedEnrollmentId` when a waitlisted learner was promoted), `NotEnrolled`, `OfferingNotFound`, `LearnerNotFound` or `InvalidRequest`.
- Offering and learner IDs of zero or less return `InvalidRequest`.
- Duplicate checks run before the eligibility check, so a learner who is already enrolled or waitlisted gets `AlreadyEnrolled` / `AlreadyWaitlisted` even if they later lost eligibility.
- `InMemoryRegistrationRepository.Seed` throws `ArgumentException` for capacity of zero or less and for null required-course or completed-course sets.
- All enrollments, including promotions, are created through `EnrollmentService.AddEnrollmentChecked`, which re-checks prerequisites and capacity and throws if either is violated. In promotion the enrollment is created before the waitlist entry is marked `Promoted`.

## Waitlist policy
FIFO among eligible learners. Ineligible entries are skipped but retained in their original queue position. This permits later eligibility changes without losing queue history.

## Persistence and concurrency
The starter uses an in-memory repository and a service-level lock to make state transitions atomic within this process. This is demonstration-level protection only. For a shared database, perform the seat check, enrollment/drop, and promotion in one transaction; enforce unique active registration constraints and lock the offering/queue (or use an equivalent concurrency-control strategy).

### Multi-instance deployment
`Enroll` and `Drop` use an in-process `lock` so that concurrent requests cannot push active enrollments past capacity. That lock only works inside one process. If several instances of the service run (a distributed environment), each has its own lock, so two instances can both see a free seat and both enroll, exceeding capacity.

In that case the capacity check and the enrollment (and, for a drop, the seat release and promotion) must happen at the database level, in a single transaction with appropriate SQL locks. For example:
- Lock the offering row (`SELECT ... WITH (UPDLOCK, ROWLOCK)` in SQL Server, or `SELECT ... FOR UPDATE` in PostgreSQL/MySQL) at the start of the transaction, so competing instances serialize per offering.
- Inside that transaction, count active enrollments, compare with capacity, then insert the enrollment or the waitlist entry.
- Do the drop, the choice of the next eligible waitlisted learner, and the promotion in the same transaction.
- Add a unique constraint on (offering, learner) for active enrollment and waiting entries, as a backstop against duplicates.
- Alternatively, use optimistic concurrency (a row version on the offering) and retry on conflict.

This is a follow-up for a database-backed implementation and is not built in this starter.

## Assumptions and tradeoffs
- One offering is handled; no catalog, terms workflow, authentication, or UI.
- Prerequisites are represented as completed course IDs.
- Capacity is a positive integer and is configured when the offering is seeded.
- Ineligible learners are rejected at initial enrollment; if eligibility changes after waitlisting, promotion skips them and leaves them waiting.
- In-memory state is not durable.
- Prerequisites are flat, not recursive. `CourseOffering.RequiredCourseIds` must contain every required course, with transitive prerequisites already expanded (for example, if course 1 needs 2, and 2 needs 3 and 5, the offering for course 1 lists 2, 3 and 5). Eligibility is a subset check: `RequiredCourseIds ⊆ Learner.CompletedCourseIds`. The service does not walk prerequisite chains.
- Flattening and cycle validation happen at seeding time, outside the enrollment service. Circular dependencies (for example, 1 needs 2 and 2 needs 1) are rejected when the offering is seeded. The prerequisite graph is finite, so flattening always terminates once cycles are excluded.
- `CompletedCourseIds` is trusted as supplied. The service does not verify it against a transcript, and waivers or transfer credit are out of scope.
- Eligibility is evaluated at enrollment and again at promotion (see Waitlist policy).
- Status: the seeding-time flattening and cycle check is an assumption of this design. It is not yet enforced in code.

### Complex prerequisites (AND / OR)
The current design supports only AND rules. `RequiredCourseIds` is a flat list, and a learner must have completed every course in it. An AND condition is simply another entry in the list, so "course 10 needs course 1 and course 2" is represented as `{1, 2}`.

There is no expression evaluation. A rule such as "course 10 needs course 1 **or** course 2" cannot be represented, and this is a known limitation of the design.

Supporting OR would need two changes:
- The prerequisite on `CourseOffering` would become an expression (for example a tree of AND/OR nodes over course IDs) instead of a list of IDs.
- `IsEligible` would have to evaluate that expression against `Learner.CompletedCourseIds`, instead of doing a subset check.

Example: course 10 requires `1 OR 2`, and course 20 requires `(1 OR 2) AND 3`.

This is out of scope. The assessment says not to build a configurable policy engine, so the flat AND-only list is kept. The rest of the enrollment and waitlist logic would not change, because it only calls `IsEligible` (at enrollment and at promotion). The seeding-time flattening and cycle validation described above would also have to handle expressions.

## Limitations and follow-up risks
- State is in memory only and the lock covers a single process. Multiple instances need database transactions and locks (see Multi-instance deployment).
- Prerequisites are AND-only and must be supplied already flattened. Cycle validation at seeding is an assumption and is not enforced in code. OR rules need an expression type.
- `CompletedCourseIds` is trusted as supplied.
- There is no way for a learner to leave the waitlist, so `WaitlistStatus.Removed` is unused.
- An enrollment that fails the `AddEnrollmentChecked` safety net throws instead of returning a result. It is unreachable through the public methods today.
- The repository is not thread-safe on its own. Reads outside the service lock (as in the CLI and tests) are only safe when no writes are running.
- The CLI demo does not show the Course 1 / Course 2 prerequisite example.
