using CourseRegistration;
using Xunit;

namespace CourseRegistration.Tests;

public sealed class EnrollmentConcurrencyTests
{
    private const int Offering = 1;

    private static (InMemoryRegistrationRepository Repo, EnrollmentService Service) Create(int capacity, int learners)
    {
        var repo = new InMemoryRegistrationRepository();
        var all = Enumerable.Range(1, learners)
            .Select(i => new Learner(i, $"Learner {i}", new HashSet<int> { 10 }))
            .ToArray();
        repo.Seed(new CourseOffering(Offering, 100, "Course", capacity, new HashSet<int> { 10 }), all);
        return (repo, new EnrollmentService(repo));
    }

    // Starts all actions at the same moment on separate threads and waits for them.
    private static void RunConcurrently(IEnumerable<Action> actions)
    {
        var list = actions.ToList();
        using var start = new ManualResetEventSlim(false);
        var tasks = list.Select(a => Task.Factory.StartNew(() =>
        {
            start.Wait();
            a();
        }, TaskCreationOptions.LongRunning)).ToArray();
        start.Set();
        Task.WaitAll(tasks);
    }

    private static void AssertInvariants(InMemoryRegistrationRepository repo, int capacity)
    {
        var active = repo.GetEnrollments(Offering).Where(x => x.Status == EnrollmentStatus.Enrolled).ToList();
        var waiting = repo.GetWaitlist(Offering).Where(x => x.Status == WaitlistStatus.Waiting).ToList();

        Assert.True(active.Count <= capacity, $"Active enrollments {active.Count} exceed capacity {capacity}.");
        Assert.Equal(active.Count, active.Select(x => x.LearnerId).Distinct().Count());
        Assert.Equal(waiting.Count, waiting.Select(x => x.LearnerId).Distinct().Count());
        Assert.Empty(active.Select(x => x.LearnerId).Intersect(waiting.Select(x => x.LearnerId)));
        Assert.Equal(waiting.Count, waiting.Select(x => x.Position).Distinct().Count());
    }

    [Fact]
    public void ConcurrentEnrollsFromManyLearners_DoNotExceedCapacity()
    {
        const int capacity = 5, learners = 100;
        var (repo, service) = Create(capacity, learners);
        var results = new System.Collections.Concurrent.ConcurrentBag<RegistrationOutcome>();

        RunConcurrently(Enumerable.Range(1, learners)
            .Select<int, Action>(id => () => results.Add(service.Enroll(Offering, id).Outcome)));

        Assert.Equal(capacity, results.Count(r => r == RegistrationOutcome.Enrolled));
        Assert.Equal(learners - capacity, results.Count(r => r == RegistrationOutcome.Waitlisted));
        Assert.Equal(capacity, repo.GetEnrollments(Offering).Count(x => x.Status == EnrollmentStatus.Enrolled));
        Assert.Equal(learners - capacity, repo.GetWaitlist(Offering).Count(x => x.Status == WaitlistStatus.Waiting));
        AssertInvariants(repo, capacity);
    }

    [Fact]
    public void ConcurrentDuplicateEnrollsFromSameLearner_CreateOnlyOneRecord()
    {
        const int attempts = 50;
        var (repo, service) = Create(capacity: 5, learners: 1);
        var results = new System.Collections.Concurrent.ConcurrentBag<RegistrationOutcome>();

        RunConcurrently(Enumerable.Range(0, attempts)
            .Select<int, Action>(_ => () => results.Add(service.Enroll(Offering, 1).Outcome)));

        Assert.Equal(1, results.Count(r => r == RegistrationOutcome.Enrolled));
        Assert.Equal(attempts - 1, results.Count(r => r == RegistrationOutcome.AlreadyEnrolled));
        Assert.Single(repo.GetEnrollments(Offering));
        Assert.Empty(repo.GetWaitlist(Offering));
    }

    [Fact]
    public void ConcurrentDuplicateEnrollsFromSameLearnerWhenFull_CreateOnlyOneWaitlistEntry()
    {
        const int attempts = 50;
        var (repo, service) = Create(capacity: 1, learners: 2);
        service.Enroll(Offering, 1);
        var results = new System.Collections.Concurrent.ConcurrentBag<RegistrationOutcome>();

        RunConcurrently(Enumerable.Range(0, attempts)
            .Select<int, Action>(_ => () => results.Add(service.Enroll(Offering, 2).Outcome)));

        Assert.Equal(1, results.Count(r => r == RegistrationOutcome.Waitlisted));
        Assert.Equal(attempts - 1, results.Count(r => r == RegistrationOutcome.AlreadyWaitlisted));
        Assert.Single(repo.GetWaitlist(Offering));
        AssertInvariants(repo, 1);
    }

    [Fact]
    public void ConcurrentDropsAndEnrolls_DoNotExceedCapacity()
    {
        const int capacity = 5, initial = 5, newcomers = 60, totalLearners = 5 + 60 + 10;
        var (repo, service) = Create(capacity, totalLearners);

        // Learners 1-5 hold the seats; 66-75 are waitlisted before the race starts.
        for (var id = 1; id <= initial; id++) service.Enroll(Offering, id);
        for (var id = 66; id <= totalLearners; id++) service.Enroll(Offering, id);

        var actions = new List<Action>();
        for (var id = 1; id <= initial; id++)
        {
            var learnerId = id;
            actions.Add(() => service.Drop(Offering, learnerId));
            actions.Add(() => service.Drop(Offering, learnerId)); // repeated drop must be harmless
        }
        for (var id = initial + 1; id <= initial + newcomers; id++)
        {
            var learnerId = id;
            actions.Add(() => service.Enroll(Offering, learnerId));
        }

        RunConcurrently(actions.OrderBy(_ => Guid.NewGuid()));

        AssertInvariants(repo, capacity);
        // Every dropped seat is refilled from the queue or by a new enroll, so the course ends full.
        Assert.Equal(capacity, repo.GetEnrollments(Offering).Count(x => x.Status == EnrollmentStatus.Enrolled));
    }
}
