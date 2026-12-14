using CourseRegistration;

var repository = new InMemoryRegistrationRepository();
var offering = new CourseOffering(1, 101, "Introduction to Finance", 2, new HashSet<int> { 10 });
repository.Seed(offering,
    new Learner(1, "Asha", new HashSet<int> { 10 }),
    new Learner(2, "Ben", new HashSet<int> { 10 }),
    new Learner(3, "Chloe", new HashSet<int> { 10 }),
    new Learner(4, "Dev", new HashSet<int>()));

var service = new EnrollmentService(repository);
Console.WriteLine(service.Enroll(1, 1).Message);
Console.WriteLine(service.Enroll(1, 2).Message);
Console.WriteLine(service.Enroll(1, 3).Message);
Console.WriteLine(service.Drop(1, 1).Message);
Console.WriteLine("Active enrollment learner IDs: " +
    string.Join(", ", repository.GetEnrollments(1)
        .Where(x => x.Status == EnrollmentStatus.Enrolled)
        .Select(x => x.LearnerId)));
