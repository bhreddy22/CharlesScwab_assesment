namespace CourseRegistration;

public sealed class InMemoryRegistrationRepository : IRegistrationRepository
{
    private readonly Dictionary<int, CourseOffering> _offerings = new();
    private readonly Dictionary<int, Learner> _learners = new();
    private readonly List<Enrollment> _enrollments = [];
    private readonly List<WaitlistEntry> _waitlist = [];
    private int _nextEnrollmentId = 1;
    private int _nextWaitlistId = 1;

    public void Seed(CourseOffering offering, params Learner[] learners)
    {
        if (offering.Capacity <= 0)
            throw new ArgumentException("Capacity must be positive.", nameof(offering));
        if (offering.RequiredCourseIds is null)
            throw new ArgumentException("RequiredCourseIds must not be null.", nameof(offering));
        if (learners.Any(l => l.CompletedCourseIds is null))
            throw new ArgumentException("CompletedCourseIds must not be null.", nameof(learners));
        _offerings[offering.Id] = offering;
        foreach (var learner in learners) _learners[learner.Id] = learner;
    }

    public CourseOffering? GetOffering(int offeringId) =>
        _offerings.GetValueOrDefault(offeringId);

    public Learner? GetLearner(int learnerId) =>
        _learners.GetValueOrDefault(learnerId);

    public void UpdateLearner(Learner learner) => _learners[learner.Id] = learner;

    public IReadOnlyList<Enrollment> GetEnrollments(int offeringId) =>
        _enrollments.Where(x => x.OfferingId == offeringId).ToList();

    public IReadOnlyList<WaitlistEntry> GetWaitlist(int offeringId) =>
        _waitlist.Where(x => x.OfferingId == offeringId)
            .OrderBy(x => x.Position).ToList();

    public Enrollment AddEnrollment(int offeringId, int learnerId, DateTimeOffset now)
    {
        var item = new Enrollment(_nextEnrollmentId++, offeringId, learnerId,
            EnrollmentStatus.Enrolled, now);
        _enrollments.Add(item);
        return item;
    }

    public void MarkDropped(int enrollmentId)
    {
        var index = _enrollments.FindIndex(x => x.Id == enrollmentId);
        if (index >= 0) _enrollments[index] = _enrollments[index] with { Status = EnrollmentStatus.Dropped };
    }

    public WaitlistEntry AddWaitlistEntry(int offeringId, int learnerId, DateTimeOffset now)
    {
        var position = _waitlist.Where(x => x.OfferingId == offeringId)
            .Select(x => x.Position).DefaultIfEmpty(0).Max() + 1;
        var item = new WaitlistEntry(_nextWaitlistId++, offeringId, learnerId,
            position, WaitlistStatus.Waiting, now);
        _waitlist.Add(item);
        return item;
    }

    public void MarkWaitlistStatus(int waitlistEntryId, WaitlistStatus status)
    {
        var index = _waitlist.FindIndex(x => x.Id == waitlistEntryId);
        if (index >= 0) _waitlist[index] = _waitlist[index] with { Status = status };
    }
}
