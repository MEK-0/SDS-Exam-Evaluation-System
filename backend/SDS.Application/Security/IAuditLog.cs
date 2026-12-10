// Yetkili işlemlerin denetim kaydını çağıran servisin işlemine ekler.
namespace SDS.Application.Security;

public sealed record AuditContext(Guid? ActorUserId = null, Guid? CourseId = null, Guid? FacultyId = null, Guid? ReversesEntryId = null);

public interface IAuditLog
{
    Task WriteAsync(
        string action,
        string targetType,
        Guid? targetId,
        string? oldValue,
        string? newValue,
        string? reason,
        CancellationToken cancellationToken,
        AuditContext? context = null);
}

public static class AuditTargetTypes
{
    public const string GradeBonus = "GradeBonus";
    public const string AuditLog = "AuditLog";
    public const string Department = "Department";
    public const string Course = "Course";
}

public static class AuditActions
{
    public const string AssistantAssigned = "CourseAssistantAssigned";
    public const string AssistantRemoved = "CourseAssistantRemoved";
    public const string ResponsibleAssigned = "CourseResponsibleAssigned";
    public const string ResponsibleRemoved = "CourseResponsibleRemoved";
    public const string DeanGranted = "DeanGranted";
    public const string DeanRevoked = "DeanRevoked";
    public const string DepartmentHeadAssigned = "DepartmentHeadAssigned";
    public const string DepartmentHeadRemoved = "DepartmentHeadRemoved";
    public const string TermStatusChanged = "TermStatusChanged";
    public const string TermResultsRecalculated = "TermResultsRecalculated";
    public const string OpticalTemplateCopied = "OpticalTemplateCopied";
    public const string LoginSucceeded = "LoginSucceeded";
    public const string LoginFailed = "LoginFailed";
    public const string PasswordChanged = "PasswordChanged";
    public const string PasswordResetApproved = "PasswordResetApproved";
    public const string PasswordResetRejected = "PasswordResetRejected";
    public const string UserCreated = "UserCreated";
    public const string UserUpdated = "UserUpdated";
    public const string CourseCreated = "CourseCreated";
    public const string CourseUpdated = "CourseUpdated";
    public const string AssessmentPlanChanged = "AssessmentPlanChanged";
    public const string ExamCompleted = "ExamCompleted";
    public const string ExamReportInfoSaved = "ExamReportInfoSaved";
    public const string CourseEvaluationSaved = "CourseEvaluationSaved";
    public const string CoordinatorLinked = "CoordinatorLinked";
    public const string LearningOutcomeAdded = "LearningOutcomeAdded";
    public const string OutcomeSetVersionChanged = "OutcomeSetVersionChanged";
    public const string BolognaImportApplied = "BolognaImportApplied";
    public const string GradesRecalculated = "GradesRecalculated";
    public const string GradeAdjusted = "GradeAdjusted";
    public const string BonusApplied = "BonusApplied";
    public const string ProjectGradesImported = "ProjectGradesImported";
    public const string OpenEndedSettingsSaved = "OpenEndedSettingsSaved";
    public const string OpenEndedGradeSaved = "OpenEndedGradeSaved";
    public const string OpenEndedGradesImported = "OpenEndedGradesImported";
    public const string AnswerKeyValidated = "AnswerKeyValidated";
    public const string AnswerKeySaved = "AnswerKeySaved";
    public const string CancellationApproved = "CancellationSuggestionApproved";
    public const string CancellationRejected = "CancellationSuggestionRejected";
    public const string QuestionPaperUploaded = "QuestionPaperUploaded";
    public const string QuestionPaperApproved = "QuestionPaperApproved";
    public const string QuestionPaperDeleted = "QuestionPaperDeleted";
    public const string BookletMappingSuggested = "BookletMappingSuggested";
    public const string BookletMappingApproved = "BookletMappingApproved";
    public const string BookletMappingRejected = "BookletMappingRejected";
    public const string FilesImported = "FilesImported";
    public const string ClassListImported = "ClassListImported";
    public const string FilesRemoved = "FilesRemoved";
    public const string ExamDeleted = "ExamDeleted";
    public const string GradedStudentsRemoved = "GradedStudentsRemoved";
    public const string MatchingRun = "StudentMatchingRun";
    public const string MatchingConfirmed = "StudentMatchingConfirmed";
    public const string MatchCreated = "StudentMatchManual";
    public const string MatchAbsent = "StudentMatchAbsent";
    public const string MatchOpticalIgnored = "StudentMatchOpticalIgnored";
    public const string MatchRemoved = "StudentMatchRemoved";
    public const string GradingPolicyChanged = "GradingPolicyChanged";
    public const string OpticalSettingsChanged = "OpticalSettingsChanged";
    public const string OpticalTemplateCreated = "OpticalTemplateCreated";
    public const string OpticalTemplateUpdated = "OpticalTemplateUpdated";
    public const string OpticalTemplateDefaultChanged = "OpticalTemplateDefaultChanged";
    public const string OpticalTemplateBound = "OpticalTemplateBound";
    public const string UndoGradeAdjustment = "GradeAdjustmentUndone";
    public const string UndoMatchDecision = "StudentMatchDecisionUndone";
    public const string UndoCancellationDecision = "CancellationDecisionUndone";
    public const string UndoGradeBonus = "GradeBonusUndone";
    public const string AuditLogExported = "AuditLogExported";
    public const string AiSuggestionGenerated = "AiSuggestionGenerated";
    public const string AiQuestionPaperParsed = "AiQuestionPaperParsed";
    public const string AiSuggestionAccepted = "AiSuggestionAccepted";
    public const string AiCommentaryGenerated = "AiCommentaryGenerated";
    public const string ExamCommentarySaved = "ExamCommentarySaved";
    public const string AiTermCommentaryGenerated = "AiTermCommentaryGenerated";
    public const string TermCommentarySaved = "TermCommentarySaved";
    public const string DepartmentEvaluationExported = "DepartmentEvaluationExported";
    public const string CourseTermEvaluationExported = "CourseTermEvaluationExported";
    public const string ReportSubmitted = "ReportSubmitted";
    public const string ReportWithdrawn = "ReportWithdrawn";
    public const string ReportRevisionRequested = "ReportRevisionRequested";
    public const string ReportAcceptanceReopened = "ReportAcceptanceReopened";
    public const string ReportAccepted = "ReportAccepted";
    public const string SystemAdminGranted = "SystemAdminGranted";
    public const string PasswordResetBySystem = "PasswordResetBySystem";
    public const string AiSettingsTested = "AiSettingsTested";

    public static readonly IReadOnlySet<string> SystemAdminVisible = new HashSet<string>
    {
        UserCreated,
        UserUpdated,
        DeanGranted,
        DeanRevoked,
        DepartmentHeadAssigned,
        DepartmentHeadRemoved,
        SystemAdminGranted,
        PasswordChanged,
        PasswordResetApproved,
        PasswordResetRejected,
        PasswordResetBySystem,
        AiSettingsTested
    };

    public static readonly IReadOnlySet<string> Undoable = new HashSet<string>
    {
        GradeAdjusted,
        BonusApplied,
        MatchCreated,
        MatchAbsent,
        MatchOpticalIgnored,
        CancellationApproved,
        CancellationRejected
    };
}
