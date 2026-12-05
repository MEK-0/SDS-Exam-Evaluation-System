// Ders ve akademik yıl uygulama servisi sözleşmelerini tanımlar.
using SDS.Application.AssessmentPlans;

namespace SDS.Application.Courses;

public interface ICourseService
{
    Task<IReadOnlyCollection<AcademicYearResponse>> GetAcademicYearsAsync(CancellationToken cancellationToken);
    Task<IReadOnlyCollection<CourseResponse>> GetCoursesAsync(CancellationToken cancellationToken);
    Task<CourseResponse?> GetCourseAsync(Guid courseId, CancellationToken cancellationToken);
    Task<CourseResponse> CreateCourseAsync(CreateCourseRequest request, CancellationToken cancellationToken);
    Task<OpenTermCoursesResponse> OpenTermCoursesAsync(OpenTermCoursesRequest request, CancellationToken cancellationToken);
    Task<CourseResponse?> UpdateCourseAsync(Guid courseId, UpdateCourseRequest request, CancellationToken cancellationToken);
    Task<IReadOnlyCollection<CourseStaffResponse>?> GetStaffAsync(Guid courseId, CancellationToken cancellationToken);
    Task<IReadOnlyCollection<AssistantCandidateResponse>?> SearchAssistantCandidatesAsync(Guid courseId, string? search, CancellationToken cancellationToken);
    Task<bool> AddAssistantAsync(Guid courseId, AddAssistantRequest request, CancellationToken cancellationToken);
    Task<bool> RemoveAssistantAsync(Guid courseId, Guid userId, CancellationToken cancellationToken);
    Task<bool> AssignInstructorAsync(Guid courseId, AssignInstructorRequest request, CancellationToken cancellationToken);
    Task<AssessmentPlanResponse?> GetAssessmentPlanAsync(Guid courseId, CancellationToken cancellationToken);
    Task<AssessmentPlanResponse?> SaveAssessmentPlanAsync(Guid courseId, SaveAssessmentPlanRequest request, CancellationToken cancellationToken);
}
