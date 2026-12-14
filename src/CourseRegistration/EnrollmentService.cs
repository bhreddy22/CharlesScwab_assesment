namespace CourseRegistration;

public sealed class EnrollmentService(IRegistrationRepository repository)
{
    private readonly object _gate = new();

    public RegistrationResult Enroll(int offeringId, int learnerId)
    {
        if (offeringId <= 0 || learnerId <= 0)
            return new(RegistrationOutcome.InvalidRequest, "Offering and learner IDs must be positive.");

        lock (_gate)
        {
            var offering = repository.GetOffering(offeringId);
            if (offering is null)
                return new(RegistrationOutcome.OfferingNotFound, "Course offering was not found.");

            var learner = repository.GetLearner(learnerId);
            if (learner is null)
                return new(RegistrationOutcome.LearnerNotFound, "Learner was not found.");

            var enrollments = repository.GetEnrollments(offeringId);
            var active = enrollments.FirstOrDefault(x =>
                x.LearnerId == learnerId && x.Status == EnrollmentStatus.Enrolled);
            if (active is not null)
                return new(RegistrationOutcome.AlreadyEnrolled, "Learner is already enrolled.", active.Id);

            var waitlist = repository.GetWaitlist(offeringId);
            if (waitlist.Any(x => x.LearnerId == learnerId && x.Status == WaitlistStatus.Waiting))
                return new(RegistrationOutcome.AlreadyWaitlisted, "Learner is already on the waitlist.");

            if (!IsEligible(offering, learner))
                return new(RegistrationOutcome.Ineligible, "Learner does not meet the prerequisites.");

            var occupied = enrollments.Count(x => x.Status == EnrollmentStatus.Enrolled);
            if (occupied < offering.Capacity)
            {
                var enrollment = AddEnrollmentChecked(offering, learner);
                return new(RegistrationOutcome.Enrolled, "Enrollment successful.", enrollment.Id);
            }

            var entry = repository.AddWaitlistEntry(offeringId, learnerId, DateTimeOffset.UtcNow);
            return new(RegistrationOutcome.Waitlisted, "Course is full; learner added to waitlist.", WaitlistPosition: entry.Position);
        }
    }

    public DropResult Drop(int offeringId, int learnerId)
    {
        if (offeringId <= 0 || learnerId <= 0)
            return new(RegistrationOutcome.InvalidRequest, "Offering and learner IDs must be positive.");

        lock (_gate)
        {
            if (repository.GetOffering(offeringId) is null)
                return new(RegistrationOutcome.OfferingNotFound, "Course offering was not found.");

            if (repository.GetLearner(learnerId) is null)
                return new(RegistrationOutcome.LearnerNotFound, "Learner was not found.");

            var enrollment = repository.GetEnrollments(offeringId).FirstOrDefault(x =>
                x.LearnerId == learnerId && x.Status == EnrollmentStatus.Enrolled);
            if (enrollment is null)
                return new(RegistrationOutcome.NotEnrolled, "Learner is not currently enrolled.");

            repository.MarkDropped(enrollment.Id);

            var offering = repository.GetOffering(offeringId)!;
            var next = repository.GetWaitlist(offeringId)
                .Where(x => x.Status == WaitlistStatus.Waiting)
                .OrderBy(x => x.Position)
                .Select(x => (Entry: x, Learner: repository.GetLearner(x.LearnerId)))
                .FirstOrDefault(x => x.Learner is not null && IsEligible(offering, x.Learner));

            if (next.Entry is null || next.Learner is null)
                return new(RegistrationOutcome.Dropped, "Drop successful; no eligible waitlisted learner to promote.");

            var promoted = AddEnrollmentChecked(offering, next.Learner);
            repository.MarkWaitlistStatus(next.Entry.Id, WaitlistStatus.Promoted);
            return new(RegistrationOutcome.Dropped, "Drop successful; next eligible learner promoted.",
                next.Learner.Id, promoted.Id);
        }
    }

    // Single gate for creating enrollments. Re-checks prerequisites and capacity so that
    // no code path can create an enrollment that violates them. The repository only stores data.
    private Enrollment AddEnrollmentChecked(CourseOffering offering, Learner learner)
    {
        if (!IsEligible(offering, learner))
            throw new InvalidOperationException(
                $"Learner {learner.Id} does not meet the prerequisites for offering {offering.Id}.");

        var occupied = repository.GetEnrollments(offering.Id).Count(x => x.Status == EnrollmentStatus.Enrolled);
        if (occupied >= offering.Capacity)
            throw new InvalidOperationException($"Offering {offering.Id} is at capacity.");

        return repository.AddEnrollment(offering.Id, learner.Id, DateTimeOffset.UtcNow);
    }

    private static bool IsEligible(CourseOffering offering, Learner learner) =>
        offering.RequiredCourseIds.All(learner.CompletedCourseIds.Contains);
}
