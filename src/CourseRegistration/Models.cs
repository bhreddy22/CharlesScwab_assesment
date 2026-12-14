namespace CourseRegistration;

public sealed record Learner(int Id, string Name, IReadOnlySet<int> CompletedCourseIds);

public sealed record CourseOffering(
    int Id,
    int CourseId,
    string CourseName,
    int Capacity,
    IReadOnlySet<int> RequiredCourseIds);

public enum EnrollmentStatus { Enrolled, Dropped }
public enum WaitlistStatus { Waiting, Promoted, Removed }

public sealed record Enrollment(
    int Id, int OfferingId, int LearnerId, EnrollmentStatus Status, DateTimeOffset EnrolledAt);

public sealed record WaitlistEntry(
    int Id, int OfferingId, int LearnerId, int Position, WaitlistStatus Status, DateTimeOffset CreatedAt);

public enum RegistrationOutcome
{
    Enrolled,
    Waitlisted,
    Dropped,
    InvalidRequest,
    AlreadyEnrolled,
    AlreadyWaitlisted,
    Ineligible,
    OfferingNotFound,
    LearnerNotFound,
    NotEnrolled
}

public sealed record RegistrationResult(
    RegistrationOutcome Outcome,
    string Message,
    int? EnrollmentId = null,
    int? WaitlistPosition = null);

public sealed record DropResult(
    RegistrationOutcome Outcome,
    string Message,
    int? PromotedLearnerId = null,
    int? PromotedEnrollmentId = null);
