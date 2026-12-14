using CourseRegistration;
using Xunit;

namespace CourseRegistration.Tests;

public sealed class EnrollmentServiceTests
{
    private static (InMemoryRegistrationRepository Repo, EnrollmentService Service) Create(int capacity = 1)
    {
        var repo = new InMemoryRegistrationRepository();
        repo.Seed(new CourseOffering(1, 100, "Course", capacity, new HashSet<int> { 10 }),
            new Learner(1, "Eligible 1", new HashSet<int> { 10 }),
            new Learner(2, "Eligible 2", new HashSet<int> { 10 }),
            new Learner(3, "Ineligible", new HashSet<int>()));
        return (repo, new EnrollmentService(repo));
    }

    [Fact]
    public void Enrolls_WhenSeatAvailable()
    {
        var (repo, service) = Create();
        Assert.Equal(RegistrationOutcome.Enrolled, service.Enroll(1, 1).Outcome);
        Assert.Single(repo.GetEnrollments(1).Where(x => x.Status == EnrollmentStatus.Enrolled));
    }

    [Fact]
    public void RejectsLearnerWhoDoesNotMeetPrerequisite()
    {
        var (_, service) = Create();
        Assert.Equal(RegistrationOutcome.Ineligible, service.Enroll(1, 3).Outcome);
    }

    [Fact]
    public void AddsEligibleLearnerToWaitlistWhenFull_AndDoesNotDuplicate()
    {
        var (_, service) = Create();
        service.Enroll(1, 1);
        Assert.Equal(RegistrationOutcome.Waitlisted, service.Enroll(1, 2).Outcome);
        Assert.Equal(RegistrationOutcome.AlreadyWaitlisted, service.Enroll(1, 2).Outcome);
    }

    [Fact]
    public void DuplicateEnrollmentDoesNotCreateAnotherRecord()
    {
        var (repo, service) = Create();
        service.Enroll(1, 1);
        Assert.Equal(RegistrationOutcome.AlreadyEnrolled, service.Enroll(1, 1).Outcome);
        Assert.Single(repo.GetEnrollments(1).Where(x => x.Status == EnrollmentStatus.Enrolled));
    }

    [Fact]
    public void DropPromotesEarliestEligibleWaitlistedLearner()
    {
        var (repo, service) = Create();
        service.Enroll(1, 1);
        service.Enroll(1, 3); // ineligible: not admitted to waitlist
        service.Enroll(1, 2);
        var result = service.Drop(1, 1);
        Assert.Equal(2, result.PromotedLearnerId);
        Assert.Contains(repo.GetEnrollments(1), x => x.LearnerId == 2 && x.Status == EnrollmentStatus.Enrolled);
    }

    [Fact]
    public void IneligibleWaitlistEntryIsSkippedAndRetained()
    {
        var repo = new InMemoryRegistrationRepository();
        repo.Seed(new CourseOffering(1, 100, "Course", 1, new HashSet<int> { 10 }),
            new Learner(1, "Enrolled", new HashSet<int> { 10 }),
            new Learner(2, "Earlier waitlist learner", new HashSet<int> { 10 }),
            new Learner(3, "Later waitlist learner", new HashSet<int> { 10 }));
        var service = new EnrollmentService(repo);

        service.Enroll(1, 1);
        service.Enroll(1, 2);
        service.Enroll(1, 3);

        // Eligibility changes after both learners have joined the waitlist.
        repo.UpdateLearner(new Learner(2, "Earlier waitlist learner", new HashSet<int>()));

        var result = service.Drop(1, 1);

        Assert.Equal(3, result.PromotedLearnerId);
        Assert.Contains(repo.GetWaitlist(1),
            x => x.LearnerId == 2 && x.Status == WaitlistStatus.Waiting);
    }

    [Fact]
    public void RepeatedDropReturnsNotEnrolled()
    {
        var (_, service) = Create();
        service.Enroll(1, 1);
        Assert.Equal(RegistrationOutcome.Dropped, service.Drop(1, 1).Outcome);
        Assert.Equal(RegistrationOutcome.NotEnrolled, service.Drop(1, 1).Outcome);
    }

    [Fact]
    public void InvalidOfferingReturnsNotFound()
    {
        var (_, service) = Create();
        Assert.Equal(RegistrationOutcome.OfferingNotFound, service.Enroll(999, 1).Outcome);
    }

    [Fact]
    public void DropReturnsDroppedAndReportsPromotion()
    {
        var (_, service) = Create();
        service.Enroll(1, 1);
        service.Enroll(1, 2);
        var result = service.Drop(1, 1);
        Assert.Equal(RegistrationOutcome.Dropped, result.Outcome);
        Assert.Equal(2, result.PromotedLearnerId);
        Assert.NotNull(result.PromotedEnrollmentId);
    }

    [Fact]
    public void AlreadyEnrolledLearnerWhoLaterBecomesIneligibleGetsAlreadyEnrolled()
    {
        var (repo, service) = Create();
        service.Enroll(1, 1);
        repo.UpdateLearner(new Learner(1, "Eligible 1", new HashSet<int>()));
        Assert.Equal(RegistrationOutcome.AlreadyEnrolled, service.Enroll(1, 1).Outcome);
    }

    [Fact]
    public void AlreadyWaitlistedLearnerWhoLaterBecomesIneligibleGetsAlreadyWaitlisted()
    {
        var (repo, service) = Create();
        service.Enroll(1, 1);
        service.Enroll(1, 2);
        repo.UpdateLearner(new Learner(2, "Eligible 2", new HashSet<int>()));
        Assert.Equal(RegistrationOutcome.AlreadyWaitlisted, service.Enroll(1, 2).Outcome);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(-1, -1)]
    public void NonPositiveIdsAreInvalidForEnrollAndDrop(int offeringId, int learnerId)
    {
        var (repo, service) = Create();
        Assert.Equal(RegistrationOutcome.InvalidRequest, service.Enroll(offeringId, learnerId).Outcome);
        Assert.Equal(RegistrationOutcome.InvalidRequest, service.Drop(offeringId, learnerId).Outcome);
        Assert.Empty(repo.GetEnrollments(1));
    }

    [Fact]
    public void DropWithUnknownLearnerOrOfferingReturnsNotFound()
    {
        var (repo, service) = Create();
        service.Enroll(1, 1);
        Assert.Equal(RegistrationOutcome.LearnerNotFound, service.Drop(1, 999).Outcome);
        Assert.Equal(RegistrationOutcome.OfferingNotFound, service.Drop(999, 1).Outcome);
        Assert.Single(repo.GetEnrollments(1), x => x.Status == EnrollmentStatus.Enrolled);
    }

    [Fact]
    public void EnrollWithUnknownLearnerReturnsNotFound()
    {
        var (_, service) = Create();
        Assert.Equal(RegistrationOutcome.LearnerNotFound, service.Enroll(1, 999).Outcome);
    }

    [Fact]
    public void SeedRejectsNonPositiveCapacityAndNullSets()
    {
        var repo = new InMemoryRegistrationRepository();
        Assert.Throws<ArgumentException>(() =>
            repo.Seed(new CourseOffering(1, 100, "C", 0, new HashSet<int>())));
        Assert.Throws<ArgumentException>(() =>
            repo.Seed(new CourseOffering(1, 100, "C", 1, null!)));
        Assert.Throws<ArgumentException>(() =>
            repo.Seed(new CourseOffering(1, 100, "C", 1, new HashSet<int>()),
                new Learner(1, "L", null!)));
    }

    private static (InMemoryRegistrationRepository Repo, EnrollmentService Service) CreateCourse1And2()
    {
        // Course 1 (offering 1) has no prerequisite. Course 2 (offering 2) requires Course 1.
        var repo = new InMemoryRegistrationRepository();
        repo.Seed(new CourseOffering(1, 1, "Course 1", 5, new HashSet<int>()));
        repo.Seed(new CourseOffering(2, 2, "Course 2", 5, new HashSet<int> { 1 }),
            new Learner(1, "Completed Course 1", new HashSet<int> { 1 }),
            new Learner(2, "Completed nothing", new HashSet<int>()));
        return (repo, new EnrollmentService(repo));
    }

    [Fact]
    public void Course1HasNoPrerequisite()
    {
        var (_, service) = CreateCourse1And2();
        Assert.Equal(RegistrationOutcome.Enrolled, service.Enroll(1, 2).Outcome);
    }

    [Fact]
    public void Course2RequiresCourse1_CompletedLearnerEnrolls()
    {
        var (repo, service) = CreateCourse1And2();
        Assert.Equal(RegistrationOutcome.Enrolled, service.Enroll(2, 1).Outcome);
        Assert.Single(repo.GetEnrollments(2), x => x.LearnerId == 1 && x.Status == EnrollmentStatus.Enrolled);
    }

    [Fact]
    public void Course2RequiresCourse1_LearnerWithoutItIsRejected()
    {
        var (repo, service) = CreateCourse1And2();
        Assert.Equal(RegistrationOutcome.Ineligible, service.Enroll(2, 2).Outcome);
        Assert.Empty(repo.GetEnrollments(2));
        Assert.Empty(repo.GetWaitlist(2));
    }

    [Fact]
    public void AllPrerequisitesMustBeCompleted()
    {
        var repo = new InMemoryRegistrationRepository();
        repo.Seed(new CourseOffering(1, 3, "Course 3", 5, new HashSet<int> { 1, 2 }),
            new Learner(1, "Both", new HashSet<int> { 1, 2 }),
            new Learner(2, "Only 1", new HashSet<int> { 1 }),
            new Learner(3, "Only 2", new HashSet<int> { 2 }));
        var service = new EnrollmentService(repo);
        Assert.Equal(RegistrationOutcome.Enrolled, service.Enroll(1, 1).Outcome);
        Assert.Equal(RegistrationOutcome.Ineligible, service.Enroll(1, 2).Outcome);
        Assert.Equal(RegistrationOutcome.Ineligible, service.Enroll(1, 3).Outcome);
    }

    [Fact]
    public void IneligibleLearnerOnWaitlistIsNeverPromotedIntoCourse2()
    {
        var (repo, service) = CreateCourse1And2();
        repo.Seed(new CourseOffering(2, 2, "Course 2", 1, new HashSet<int> { 1 }),
            new Learner(1, "Completed Course 1", new HashSet<int> { 1 }),
            new Learner(3, "Also completed", new HashSet<int> { 1 }));
        service.Enroll(2, 1);
        service.Enroll(2, 3); // waitlisted
        repo.UpdateLearner(new Learner(3, "Also completed", new HashSet<int>())); // loses eligibility
        var result = service.Drop(2, 1);
        Assert.Null(result.PromotedLearnerId);
        Assert.DoesNotContain(repo.GetEnrollments(2), x => x.LearnerId == 3);
    }

    [Fact]
    public void PromotesInFifoOrderAcrossSeveralDrops()
    {
        var repo = new InMemoryRegistrationRepository();
        repo.Seed(new CourseOffering(1, 100, "Course", 2, new HashSet<int> { 10 }),
            Enumerable.Range(1, 6).Select(i => new Learner(i, $"L{i}", new HashSet<int> { 10 })).ToArray());
        var service = new EnrollmentService(repo);
        foreach (var id in new[] { 1, 2, 3, 4, 5, 6 }) service.Enroll(1, id); // 1,2 enrolled; 3,4,5,6 waitlisted

        Assert.Equal(3, service.Drop(1, 1).PromotedLearnerId);
        Assert.Equal(4, service.Drop(1, 2).PromotedLearnerId);
        Assert.Equal(5, service.Drop(1, 3).PromotedLearnerId);
        Assert.Equal(6, service.Drop(1, 4).PromotedLearnerId);
        Assert.Null(service.Drop(1, 5).PromotedLearnerId);
    }
}
