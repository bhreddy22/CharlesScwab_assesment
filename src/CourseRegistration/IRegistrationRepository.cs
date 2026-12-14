namespace CourseRegistration;

public interface IRegistrationRepository
{
    CourseOffering? GetOffering(int offeringId);
    Learner? GetLearner(int learnerId);
    void UpdateLearner(Learner learner);
    IReadOnlyList<Enrollment> GetEnrollments(int offeringId);
    IReadOnlyList<WaitlistEntry> GetWaitlist(int offeringId);
    Enrollment AddEnrollment(int offeringId, int learnerId, DateTimeOffset now);
    void MarkDropped(int enrollmentId);
    WaitlistEntry AddWaitlistEntry(int offeringId, int learnerId, DateTimeOffset now);
    void MarkWaitlistStatus(int waitlistEntryId, WaitlistStatus status);
}
