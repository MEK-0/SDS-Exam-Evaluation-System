/* Backend API yanıtlarında kullanılan ortak frontend tiplerini tanımlar. */
export interface ApiResponse<T> { success: boolean; data: T | null; message: string | null; errors: string[] | null; }

export type AppRole = 'Dean' | 'DepartmentHead' | 'Instructor';
export interface AuthUser {
  id: string;
  username: string;
  displayName: string;
  roles: string[];
  departmentId: string | null;
  managedDepartmentIds: string[];
  managedFacultyIds: string[];
  managedDepartmentNames?: string[];
  mustChangePassword: boolean;
}
export type UserRole = 'Admin' | 'AdminInstructor' | 'Instructor';
export interface ManagedUser { id: string; username: string; displayName: string; personnelNumber: string | null; role: UserRole; isActive: boolean; mustChangePassword: boolean; departmentId: string | null; }
export interface UserRoleAssignment { id: string; role: string; facultyId: string | null; facultyName: string | null; departmentId: string | null; departmentName: string | null; }
export interface ManagedCourse { id: string; code: string; name: string; isAssigned: boolean; }
export interface CreateManagedUserResponse { user: ManagedUser; temporaryPassword: string; }
export interface PasswordResetRequest { id: string; userId: string; displayName: string; username: string; status: 'Pending' | 'Approved' | 'Rejected'; requestedAt: string; processedAt: string | null; }
export interface PasswordResetApprovalResponse { request: PasswordResetRequest; temporaryPassword: string; }
export type MakeUpPolicy = 'ReplacesFinal' | 'OnlyIfHigher';
export interface GradingPolicy {
  id: string;
  aaMinimum: number;
  baMinimum: number;
  bbMinimum: number;
  cbMinimum: number;
  ccMinimum: number;
  dcMinimum: number;
  midtermWeight: number;
  finalWeight: number;
  makeUpWeight: number;
  updatedAt: string;
  facultyId: string;
  facultyName: string;
  versionNo: number;
  effectiveTermId: string | null;
  effectiveTermName: string;
  makeUpPolicy: MakeUpPolicy;
  reason: string;
  createdByName: string;
  outcomeSuccessThreshold?: number;
}
export interface UpdateGradingPolicyInput {
  aaMinimum: number;
  baMinimum: number;
  bbMinimum: number;
  cbMinimum: number;
  ccMinimum: number;
  dcMinimum: number;
  midtermWeight: number;
  finalWeight: number;
  makeUpWeight: number;
  makeUpPolicy: MakeUpPolicy;
  facultyId?: string;
  effectiveTermId?: string;
  reason: string;
  outcomeSuccessThreshold?: number;
}
export interface OpticalSystemSettings { id: string; studentNumberStart: number; studentNumberLength: number; studentNameStart: number | null; studentNameLength: number | null; bookletTypeStart: number; bookletTypeLength: number; examTypeStart: number | null; examTypeLength: number | null; answersStart: number; answersLength: number; encodingName: string; updatedAt: string; }
export interface LoginResponse { accessToken: string; expiresAt: string; mustChangePassword: boolean; user: AuthUser; }
export interface Course { id: string; code: string; name: string; academicYearId: string; academicYear: string; instructorCount: number; examCount: number; termEvaluationAvailable: boolean; departmentId: string; department: string; termId: string; term: string; termSeason: TermSeason; catalogCourseId: string; outcomeSetVersionId: string | null; canEdit: boolean; canManageStaff: boolean; canManageResponsibles: boolean; reportStatus: ReportSubmissionStatus; canSubmitReport: boolean; canWithdrawReport: boolean; reportRevisionNote: string | null; reportSubmittedAt: string | null; reportLocked: boolean; }
export type ReportSubmissionStatus = 'Draft' | 'Submitted' | 'RevisionRequested' | 'Accepted';
export interface ReportTransition { from: ReportSubmissionStatus; to: ReportSubmissionStatus; actorName: string; createdAt: string; note: string | null; }
export interface ReportSubmission { courseId: string; status: ReportSubmissionStatus; submittedAt: string | null; submittedByName: string | null; revisionNote: string | null; canSubmit: boolean; canWithdraw: boolean; canReview: boolean; includedReports: string[]; history: ReportTransition[]; }
export interface PendingReviewCount { count: number; }
export type TermSeason = 'Fall' | 'Spring';
export type TermStatus = 'Open' | 'Closed' | 'Archived';
export type CourseStaffKind = 'Responsible' | 'Assistant';
export interface CourseStaffMember { userId: string; displayName: string; username: string; kind: CourseStaffKind; createdAt: string; }
export interface AssistantCandidate { id: string; displayName: string; username: string; departmentName: string | null; }
export interface OrganizationUserRef { userId: string; displayName: string; }
export interface TermNode { id: string; academicYearId: string; academicYear: string; season: TermSeason; status: TermStatus; }
export interface AcademicYearNode { id: string; name: string; isActive: boolean; terms: TermNode[]; }
export interface DepartmentNode { id: string; facultyId: string; name: string; heads: OrganizationUserRef[]; }
export interface FacultyNode { id: string; name: string; deans: OrganizationUserRef[]; departments: DepartmentNode[]; academicYears: AcademicYearNode[]; }
export interface Organization { faculties: FacultyNode[]; }
export interface IncompleteCourse {
  courseId: string;
  code: string;
  name: string;
  departmentName: string;
  missingComponents: ExamType[];
  missingComponentNames: string[];
  studentCount: number;
}
export interface UnsubmittedCourse { courseId: string; code: string; name: string; departmentName: string; reportStatus: ReportSubmissionStatus; }
export interface TermClosePreview { termId: string; incompleteCourses: IncompleteCourse[]; unsubmittedCourses: UnsubmittedCourse[]; }
export interface AcademicYear { id: string; name: string; isActive: boolean; }
export type ExamType = 'Midterm' | 'Final' | 'MakeUp' | 'Project' | 'Homework' | 'Practice' | 'Quiz';
export type PlanMakeUpRule = 'FacultyRule' | 'ReplacesFinal' | 'OnlyIfHigher';
export type ComponentCombineRule = 'Average' | 'Latest';
export interface AssessmentPlanWeights {
  midtermWeight: number;
  finalWeight: number;
  projectWeight: number;
  homeworkWeight: number;
  practiceWeight: number;
  quizWeight: number;
}
export type AssessmentGroup = 'Midterm' | 'Final';
export interface AssessmentGroupMember { component: ExamType; group: AssessmentGroup; weight: number; effectiveWeight: number; }
export interface AssessmentGroups { midtermGroupWeight: number; finalGroupWeight: number; members: AssessmentGroupMember[]; }
export interface AssessmentGroupsInput {
  midtermGroupWeight: number;
  finalGroupWeight: number;
  midtermExamWeight: number;
  finalExamWeight: number;
  components: Array<{ component: ExamType; group: AssessmentGroup; weight: number }>;
}
export interface SaveAssessmentPlanInput extends Partial<AssessmentPlanWeights> {
  groups?: AssessmentGroupsInput;
  makeUpRule: PlanMakeUpRule;
  combineRule: ComponentCombineRule;
  reason: string;
}
export interface AssessmentPlanVersion extends AssessmentPlanWeights {
  id: string;
  versionNo: number;
  makeUpRule: PlanMakeUpRule;
  combineRule: ComponentCombineRule;
  reason: string;
  createdAt: string;
  createdByName: string;
  groups?: AssessmentGroups | null;
}
export interface AssessmentPlan extends AssessmentPlanWeights {
  courseId: string;
  isDefault: boolean;
  versionId: string | null;
  versionNo: number;
  makeUpRule: PlanMakeUpRule;
  effectiveMakeUpPolicy: MakeUpPolicy;
  combineRule: ComponentCombineRule;
  canEdit: boolean;
  isLocked: boolean;
  termStatus?: TermStatus;
  versions: AssessmentPlanVersion[];
  groups?: AssessmentGroups | null;
  isLegacy?: boolean;
}
export type EvaluationType = 'MultipleChoice' | 'OpenEnded' | 'Mixed';
export interface Exam { id: string; courseId: string; examType: ExamType; evaluationType: EvaluationType; status: 'Draft' | 'Completed'; createdAt: string; opticalTemplateId: string; opticalTemplateName: string; opticalTemplateVersionId: string; opticalTemplateVersionNo: number; }
export interface OpticalRecordPreview { lineNumber: number; studentNumber: string; studentName: string; bookletType: string; answers: string; isValid: boolean; errorMessage: string | null; isAnswerKey: boolean; examTypeValue: string; }
export interface StudentPreview { rowNumber: number; studentNumber: string; firstName: string; lastName: string; sourceFileName: string; }
export interface ImportIssue { source: string; rowNumber: number | null; message: string; }
export interface ImportPreview { importId: string; opticalFileName: string; classListFileName: string; classListFileNames: string[]; totalOpticalRecordCount: number; validOpticalRecordCount: number; invalidOpticalRecordCount: number; studentCount: number; opticalRecords: OpticalRecordPreview[]; students: StudentPreview[]; issues: ImportIssue[]; warnings: ImportIssue[]; createdAt: string; removedUngradedStudentCount?: number; removedGradedStudentCount?: number; templateSuggestion?: OpticalTemplateSuggestion | null; }
export type AnswerKeyStatus = 'Draft' | 'Validated';
export type ExamQuestionStatus = 'Active' | 'Cancelled';
export type CancelledQuestionPolicy = 'ExcludeFromTotal' | 'RedistributeToActiveQuestions';
export type QuestionScoreSource = 'Optical' | 'Manual';
export type QuestionCancellationPolicy = 'AwardFullPoints' | 'DeductAndScale';
export type CancellationSuggestionStatus = 'Pending' | 'Approved' | 'Rejected';
export interface AnswerKeyQuestion { id: string; canonicalQuestionNumber: number; points: number; status: ExamQuestionStatus; source: QuestionScoreSource; }
export interface CancellationSuggestion {
  id: string;
  sourceBookletCode: string;
  sourceQuestionNumber: number;
  targetBookletCode: string;
  targetQuestionNumber: number;
  policy: QuestionCancellationPolicy;
  status: CancellationSuggestionStatus;
  createdAt: string;
  decidedAt: string | null;
}
export interface CancellationSuggestionsResponse { items: CancellationSuggestion[]; pendingCount: number; }
export interface BookletQuestion { id: string; examQuestionId: string; examQuestionNumber: number; displayQuestionNumber: number; acceptedAnswers: string[]; points: number; status: ExamQuestionStatus; cancellationPolicy: QuestionCancellationPolicy; }
export interface AnswerKeyBooklet { id: string; bookletCode: string; questionCount: number; questions: BookletQuestion[]; }
export interface AnswerKey { id: string; examId: string; maximumScore: number; questionCount: number; dynamicScoring: boolean; allowMultipleAnswers: boolean; cancelledQuestionPolicy: CancelledQuestionPolicy; status: AnswerKeyStatus; updatedAt: string; isComplete: boolean; questions: AnswerKeyQuestion[]; booklets: AnswerKeyBooklet[]; validationIssues: string[]; cancellationSuggestions: CancellationSuggestion[]; pendingCancellationSuggestionCount: number; droppedOutcomeLinkCount: number; manualQuestions?: ManualQuestion[] | null; }
export interface ManualQuestion { questionNumber: number; points: number; }
export interface ManualQuestionInput { points: number; }
export interface AnswerKeyVersion {
  id: string;
  versionNo: number;
  status: AnswerKeyStatus;
  maximumScore: number;
  questionCount: number;
  createdAt: string;
  createdByUserId: string | null;
  createdByName: string;
  isCurrent: boolean;
}
export interface AnswerKeyQuestionInput { canonicalQuestionNumber: number; points: number; status: ExamQuestionStatus; source?: QuestionScoreSource; }
export interface BookletQuestionInput { examQuestionNumber: number; displayQuestionNumber: number; acceptedAnswers: string[]; status?: ExamQuestionStatus; cancellationPolicy?: QuestionCancellationPolicy; }
export interface AnswerKeyBookletInput { bookletCode: string; questions: BookletQuestionInput[]; }
export interface UpdateAnswerKeyInput { maximumScore: number; questionCount: number; dynamicScoring: boolean; allowMultipleAnswers: boolean; cancelledQuestionPolicy: CancelledQuestionPolicy; questions: AnswerKeyQuestionInput[]; booklets: AnswerKeyBookletInput[]; manualQuestions?: ManualQuestionInput[]; confirmScoreReset?: boolean; }
export interface OpticalRecord { id: string; lineNumber: number; studentNumber: string; studentName: string; bookletType: string; answers: string; isValid: boolean; errorMessage: string | null; isAnswerKey: boolean; }
export type StudentMatchType = 'Exact' | 'Normalized' | 'Manual';
export type StudentMatchStatus = 'Matched' | 'Unmatched' | 'Conflict' | 'Absent';
export interface MatchingSummary { totalClassListCount: number; totalOpticalRecordCount: number; exactMatchCount: number; normalizedMatchCount: number; manualMatchCount: number; unmatchedStudentCount: number; unmatchedOpticalRecordCount: number; conflictCount: number; isCalculated: boolean; isConfirmed: boolean; canConfirm: boolean; suggestedMatchCount: number; absentSuggestionCount: number; invalidOpticalCount: number; }
export interface MatchingRecord { matchId: string | null; importedStudentId: string | null; opticalExamRecordId: string | null; studentNumber: string; studentName: string; opticalStudentNumber: string; opticalStudentName: string; bookletType: string; matchType: StudentMatchType; status: StudentMatchStatus; isAbsent: boolean; issue: string | null; isInvalidOptical: boolean; }
export type MatchSuggestionKind = 'SimilarNumber' | 'Absent';
export interface MatchSuggestion {
  kind: MatchSuggestionKind;
  importedStudentId: string;
  opticalExamRecordId: string | null;
  studentNumber: string;
  studentName: string;
  opticalStudentNumber: string;
  opticalStudentName: string;
  reason: string;
}
export interface MatchingResponse { summary: MatchingSummary; records: MatchingRecord[]; updatedAt: string | null; suggestions: MatchSuggestion[]; }
export type GradeStatus = 'Graded' | 'Absent' | 'NotEntered' | 'Incomplete';
export interface GradeRow { resultId: string; importedStudentId: string; studentNumber: string; studentName: string; rawScore: number | null; adjustedScore: number | null; adjustmentAmount: number; projectScore: number | null; status: GradeStatus; updatedAt: string; letterGrade: string | null; scaledScore: number | null; isManuallyAdjusted: boolean; }
export interface GradeSummary { totalStudentCount: number; gradedStudentCount: number; absentStudentCount: number; averageScore: number | null; medianScore: number | null; standardDeviation: number | null; highestScore: number | null; lowestScore: number | null; }
export interface GradesResponse { rows: GradeRow[]; summary: GradeSummary; calculatedAt: string | null; pendingCancellationSuggestionCount: number; maximumScore: number; manuallyAdjustedStudentIds: string[] | null; isFinalized: boolean; finalizedAt: string | null; manualScoreConflictStudentIds?: string[] | null; }
export interface OpenEndedGradeImportResponse { grades: GradesResponse; importedCount: number; issues: string[]; }
export interface ProjectGradeImportResponse { grades: GradesResponse; importedCount: number; issues: string[]; }
export interface LearningOutcome { id: string; courseId: string; description: string; displayOrder: number; updatedAt: string; code: string; }
export interface BookletQuestionMappingItem { referenceQuestionNumber: number; bookletQuestionNumber: number; choiceMap?: string | null; }
export type BookletSuggestionSource = 'Text' | 'Ai';
export interface BookletMappingSuggestion { bookletCode: string; referenceBookletCode: string; referenceQuestionNumber: number; bookletQuestionNumber: number; choiceMap: string | null; source: BookletSuggestionSource; confidence: number; }
export interface BookletQuestionText { bookletCode: string; questionNumber: number; text: string; }
export interface ApproveBookletSuggestionInput { bookletCode: string; referenceQuestionNumber: number; bookletQuestionNumber: number; choiceMap: string | null; }
export interface BookletQuestionMapping { referenceBookletCode: string; bookletCode: string; items: BookletQuestionMappingItem[]; }
export interface QuestionShare { questionNumber: number; sharePercent: number; }
export interface LearningOutcomeQuestionMapping { learningOutcomeId: string; questionNumbers: number[]; shares?: QuestionShare[]; }
export interface LearningOutcomePage { outcomes: LearningOutcome[]; bookletMappings: BookletQuestionMapping[]; questionMappings: LearningOutcomeQuestionMapping[]; questionCount: number; isMultipleChoice: boolean; isComplete: boolean; opticalQuestionCount?: number; suggestions?: BookletMappingSuggestion[] | null; questionTexts?: BookletQuestionText[] | null; warnings?: string[] | null; suggestionNote?: string | null; }
export interface AnalysisSummary { totalStudents: number; participatingStudents: number; average: number | null; median: number | null; standardDeviation: number | null; minimum: number | null; maximum: number | null; successRate: number | null; successThreshold: number | null; successMessage: string | null; passedCount?: number | null; averageExcludingLowScores?: number | null; outcomeSuccessThreshold?: number | null; absentStudents?: number | null; }
export interface AnalysisGeneral { courseCode: string; courseName: string; examType: string; examFormat: string; questionCount: number; maximumScore: number; }
export interface AnalysisStudent { studentId: string; studentNumber: string; studentName: string; status: string; score: number | null; }
export interface StudentQuestion { questionNumber: number; studentAnswer: string; acceptedAnswer: string; isCorrect: boolean; isBlank: boolean; }
export interface AnalysisStudentDetail { studentId: string; studentNumber: string; studentName: string; status: string; bookletCode: string | null; rawScore: number | null; adjustedScore: number | null; correctCount: number; wrongCount: number; blankCount: number; questions: StudentQuestion[]; manualQuestions?: StudentManualQuestion[] | null; opticalScore?: number | null; manualScore?: number | null; learningOutcomes?: StudentOutcome[] | null; }
export interface StudentManualQuestion { questionNumber: number; points: number | null; maximumPoints: number; }
export interface ScoreDistribution { label: string; count: number; }
export interface QuestionAnalysis { questionNumber: number; successRate: number; correctCount: number; participatingCount: number; maximumPoints?: number | null; averageScore?: number | null; wrongCount?: number | null; blankCount?: number | null; correctRate?: number | null; wrongRate?: number | null; blankRate?: number | null; difficulty?: number | null; difficultyLevel?: number | null; discrimination?: number | null; discriminationNote?: string | null; points?: number | null; meanPoints?: number | null; }
export interface Choice { option: string; count: number; percentage: number; isCorrect: boolean; upperGroupCount?: number | null; lowerGroupCount?: number | null; isNonFunctional?: boolean; needsReview?: boolean; }
export interface BookletChoiceBreakdown { bookletCode: string; bookletQuestionNumber: number; choices: Choice[]; blankCount: number; participatingCount: number; }
export interface ChoiceDistribution { questionNumber: number; bookletCode: string; choices: Choice[]; blankCount: number; participatingCount: number; groupSize?: number | null; groupNote?: string | null; booklets?: BookletChoiceBreakdown[] | null; }
export interface LearningOutcomeAnalysis { id: string; description: string; questionNumbers: number[]; successRate: number | null; distributedPoints: number; shares: QuestionShare[]; code?: string; status?: string; measuringQuestionCount?: number; studentCount?: number; roundedSuccessRate?: number | null; contributions?: OutcomeContribution[] | null; }
export interface OutcomeContribution { questionNumber: number; points: number; sharePercent: number; isExcluded: boolean; successRate: number | null; contribution: number | null; }
export interface StudentOutcome { id: string; code: string; description: string; successRate: number | null; status: string; contributions: OutcomeContribution[]; }
export interface LetterCount { letter: string; count: number; percentage: number; }
export interface ScoreRange { label: string; count: number; percentage: number; }
export interface OpenEndedDistribution { questionNumber: number; maximumPoints: number; participatingCount: number; averageScore: number | null; bands: ScoreRange[]; }
export interface ExamReportInfo { examId: string; examDate: string | null; evaluationNote: string | null; isLocked?: boolean; }
export interface SaveExamReportInfoInput { examDate: string | null; evaluationNote: string | null; }
export type ReportFormat = 'xlsx' | 'pdf' | 'docx';
export type ReportTarget = 'analysis' | 'grades' | 'term' | 'comparison' | 'student' | 'outcomes' | 'samplePapers' | 'samplePapersOptical' | 'department' | 'faculty' | 'courseFile';
export interface ReportDownloadParams {
  studentNumber?: string;
  termId?: string;
  anonymous?: boolean;
  perGroup?: number;
}
export interface DownloadedReport { blob: Blob; fileName: string; }
export interface AnalysisResponse { summary: AnalysisSummary; general: AnalysisGeneral; students: AnalysisStudent[]; selectedStudent: AnalysisStudentDetail | null; scoreDistribution: ScoreDistribution[]; questions: QuestionAnalysis[]; choices: ChoiceDistribution[]; learningOutcomes: LearningOutcomeAnalysis[]; letterDistribution?: LetterCount[] | null; scoreRanges?: ScoreRange[] | null; openEndedDistributions?: OpenEndedDistribution[] | null; }
export interface OpenEndedSettings { examId: string; questionCount: number; maximumScore: number; updatedAt: string; questionPoints?: number[] | null; }
export interface SaveOpenEndedSettingsInput {
  questionCount: number;
  maximumScore: number;
  questionPoints?: number[];
  distributeEqually?: boolean;
  confirmScoreReset?: boolean;
}
export interface QuestionScoreInput { questionNumber: number; points: number | null; }
export interface StudentQuestionScoresInput { importedStudentId: string; scores: QuestionScoreInput[]; }
export interface SaveQuestionScoresInput { students: StudentQuestionScoresInput[]; reason: string; confirmOverrideReplacement?: boolean; }
export interface QuestionMaximum { questionNumber: number; maximumPoints: number; }
export interface StudentQuestionScore { questionNumber: number; points: number | null; }
export interface StudentScoreRow {
  importedStudentId: string;
  studentNumber: string;
  studentName: string;
  status: GradeStatus;
  scores: StudentQuestionScore[];
  enteredTotal: number;
  rawScore: number | null;
  adjustedScore: number | null;
  isEntryComplete: boolean;
  hasOpticalRecord: boolean | null;
  hasConflict: boolean;
  opticalScore: number | null;
  canRestoreOpticalScore?: boolean;
}
export interface QuestionScoreSheet {
  examId: string;
  maximumScore: number;
  isFinalized: boolean;
  questions: QuestionMaximum[];
  students: StudentScoreRow[];
  conflictCount: number;
}
export interface TermAnalysisSummary { totalStudents: number; participatingStudents: number; weightedAverage: number | null; successRate: number | null; midtermAverage: number | null; finalAverage: number | null; makeUpAverage: number | null; effectiveExamLabel: string; midtermWeight: number; finalWeight: number; neverAttendedStudents?: number | null; passedCount?: number | null; median?: number | null; standardDeviation?: number | null; minimum?: number | null; maximum?: number | null; passThreshold?: number | null; }
export interface TermStudent { studentNumber: string; studentName: string; midtermScore: number | null; finalScore: number | null; makeUpScore: number | null; effectiveExamScore: number | null; weightedScore: number | null; letterGrade: string | null; status: string; projectScore?: number | null; homeworkScore?: number | null; practiceScore?: number | null; quizScore?: number | null; neverAttended?: boolean | null; midtermGroupScore?: number | null; finalGroupScore?: number | null; }
export interface TermGroupInfo { midtermGroupWeight: number; finalGroupWeight: number; }
export interface TermComponent { component: ExamType; weight: number; average: number | null; }
export interface TermAnalysisResponse { summary: TermAnalysisSummary; students: TermStudent[]; letterDistribution: Array<{ letter: string; count: number }>; scoreDistribution: ScoreDistribution[]; isFrozen: boolean; outcomeNotice?: OutcomeDefinitionNotice | null; components?: TermComponent[] | null; methodVersion?: number | null; freezeNotice?: string | null; groups?: TermGroupInfo | null; }
export interface OutcomeDefinitionNotice { message: string; exams: Array<{ examType: ExamType; versionNo: number }>; }

export type OpticalEncodingMode = 'Auto' | 'Utf8' | 'Windows1254';
export interface OpticalTemplateVersion {
  id: string;
  versionNo: number;
  studentNumberStart: number;
  studentNumberLength: number;
  studentNameStart: number | null;
  studentNameLength: number | null;
  bookletTypeStart: number;
  bookletTypeLength: number;
  examTypeStart: number | null;
  examTypeLength: number | null;
  answersStart: number;
  answersLength: number;
  blankMarkChar: string;
  doubleMarkChar: string;
  encodingMode: OpticalEncodingMode;
  createdAt: string;
  createdByUserId: string | null;
  createdByName: string;
}
export interface OpticalTemplate { id: string; name: string; isDefault: boolean; versionCount: number; currentVersion: OpticalTemplateVersion; createdAt: string; facultyId: string | null; facultyName: string; isSystem: boolean; }
export interface CopyOpticalTemplateRequest { name?: string; facultyId?: string; }
export interface SaveOpticalTemplateRequest {
  name: string;
  studentNumberStart: number;
  studentNumberLength: number;
  studentNameStart: number | null;
  studentNameLength: number | null;
  bookletTypeStart: number;
  bookletTypeLength: number;
  examTypeStart: number | null;
  examTypeLength: number | null;
  answersStart: number;
  answersLength: number;
  blankMarkChar: string;
  doubleMarkChar: string;
  encodingMode: OpticalEncodingMode;
  isDefault: boolean;
  facultyId?: string;
}

export interface AuditEntry {
  id: string;
  createdAt: string;
  actorUserId: string | null;
  actorName: string | null;
  action: string;
  targetType: string;
  targetId: string | null;
  courseId: string | null;
  courseCode: string | null;
  courseName: string | null;
  oldValue: string | null;
  newValue: string | null;
  reason: string | null;
  reversesEntryId: string | null;
  reversedByEntryId: string | null;
  canUndo: boolean;
}
export interface AuditEntryPage { items: AuditEntry[]; page: number; pageSize: number; totalCount: number; }
export interface AuditEntryFilters { page: number; pageSize: number; from?: string; to?: string; action?: string; actorUserId?: string; targetType?: string; courseId?: string; }

export type CatalogCourseType = 'Compulsory' | 'Elective';
export type LearningOutcomeSource = 'Migration' | 'Manual' | 'Json' | 'Excel' | 'Live' | 'Snapshot';
export interface CatalogCourse {
  id: string;
  departmentId: string;
  code: string;
  name: string;
  semester: number | null;
  season: TermSeason | null;
  ects: number | null;
  credit: number | null;
  type: CatalogCourseType | null;
  coordinatorUserId: string | null;
  coordinatorUsername: string | null;
  coordinatorName: string | null;
  isActive: boolean;
  currentVersionId: string | null;
  currentVersionNo: number | null;
  outcomeCount: number;
}
export interface CatalogOutcome { id: string; code: string; description: string; displayOrder: number; }
export interface OutcomeSetVersion { id: string; versionNo: number; source: LearningOutcomeSource; createdAt: string; outcomes: CatalogOutcome[]; }
export interface CatalogCourseDetail { course: CatalogCourse; currentVersion: OutcomeSetVersion | null; versionCount: number; }
export interface CourseOutcomeSet {
  courseId: string;
  catalogCourseId: string;
  boundVersion: OutcomeSetVersion | null;
  currentVersion: OutcomeSetVersion | null;
  canChange: boolean;
  blockedReason: string | null;
  draftMappingCount: number;
}
export interface AffectedExam { examId: string; examType: ExamType; removedMappingCount: number; }
export interface ChangeOutcomeSetResult { outcomeSet: CourseOutcomeSet; removedMappingCount: number; affectedExams: AffectedExam[]; }

export type BolognaChangeKind = 'New' | 'Changed' | 'Removed';
export type OutcomeChangeKind = 'Added' | 'Changed' | 'Removed';
export interface BolognaFieldChange { field: string; oldValue: string | null; newValue: string | null; }
export interface BolognaOutcomeChange { kind: OutcomeChangeKind; oldCode: string | null; oldDescription: string | null; newCode: string | null; newDescription: string | null; }
export interface BolognaCourseDiff {
  code: string;
  name: string;
  kind: BolognaChangeKind;
  fieldChanges: BolognaFieldChange[];
  outcomeChanges: BolognaOutcomeChange[];
  coordinatorChanged: boolean;
  warnings: string[];
}
export interface MissingCoordinator { username: string; displayName: string; courseCodes: string[]; }
export interface BolognaPreview {
  previewId: string;
  departmentId: string;
  source: LearningOutcomeSource;
  retrievedAt: string;
  fallbackReason: string | null;
  totalCourses: number;
  unchangedCount: number;
  courses: BolognaCourseDiff[];
  warnings: string[];
  missingCoordinators: MissingCoordinator[];
}
export interface ApplyBolognaResult { newCourses: number; updatedCourses: number; deactivatedCourses: number; newOutcomeVersions: number; }

export type PasswordDelivery = 'File' | 'Response';
export interface CoordinatorAccount { userId: string; username: string; displayName: string; temporaryPassword: string | null; }
export interface CoordinatorAccountsResult { passwordDelivery: PasswordDelivery; created: CoordinatorAccount[]; linkedExisting: string[]; linkedCourseCount: number; }

export interface CreateCourseInput { catalogCourseId: string; termId: string; responsibleUserId?: string; }
export interface CourseWithoutResponsible { courseId: string; code: string; name: string; coordinatorName: string | null; }
export interface OpenTermCoursesResult { candidateCount: number; openedCount: number; skippedCount: number; withoutResponsible: CourseWithoutResponsible[]; }

export interface OpticalTemplateSuggestion {
  templateId: string;
  templateName: string;
  versionNo: number;
  validRecordCount: number;
  totalRecordCount: number;
  matchedStudentCount: number;
  message: string;
}

export type QuestionPaperFormat = 'Pdf' | 'Docx';

export interface UnreadableField {
  field: string;
  reason: string;
}

export interface PaperOption {
  label: string;
  text: string | null;
}

export interface ApprovedQuestion {
  number: number;
  text: string | null;
  options: PaperOption[];
  answer: string | null;
  points: number | null;
}

export interface ParsedPaperQuestion extends ApprovedQuestion {
  unreadable: UnreadableField[];
  notes: string[];
  page?: number | null;
  answerSource?: 'marked_on_paper' | 'answer_table' | 'none' | null;
  answerEvidence?: string | null;
  answerEvidencePage?: number | null;
}

export interface QuestionPaperParseResult {
  parsed: boolean;
  error: string | null;
  questions: ParsedPaperQuestion[];
  warnings: string[];
}

export interface QuestionPaper {
  id: string;
  versionNo: number;
  fileName: string;
  format: QuestionPaperFormat;
  sizeBytes: number;
  isParseable: boolean;
  parseError: string | null;
  uploadedAt: string;
  uploadedByName: string;
  bookletCode?: string | null;
}

export type QuestionPaperParseSource = 'Rule' | 'Ai' | 'ManuallyEdited';

export interface QuestionPaperAiParse {
  model: string;
  parsedAt: string;
  result: QuestionPaperParseResult;
}

export interface QuestionPaperApproval {
  id: string;
  questionPaperId: string;
  versionNo: number;
  approvedAt: string;
  approvedByName: string;
  questions: ApprovedQuestion[];
  source: QuestionPaperParseSource;
  aiModel: string | null;
  bookletCode?: string | null;
  suggestion?: BookletSuggestionSummary | null;
}

export interface BookletSuggestionSummary {
  bookletCode: string;
  questionCount: number;
  textMatched: number;
  aiMatched: number;
  unmatched: number;
  message: string;
}

export interface BookletPaperStatus {
  bookletCode: string;
  isReference: boolean;
  paperCount: number;
  approval: QuestionPaperApproval | null;
}

export interface QuestionPaperList {
  papers: QuestionPaper[];
  approval: QuestionPaperApproval | null;
  booklets?: BookletPaperStatus[] | null;
}

export interface QuestionPaperPreview {
  paper: QuestionPaper;
  result: QuestionPaperParseResult;
}

export interface TermOutcomeValue { outcomeId: string; successRate: number | null; earnedPoints: number; distributedPoints: number; }
export interface TermComparisonRow {
  courseId: string;
  termId: string;
  academicYear: string;
  season: TermSeason;
  termName: string;
  status: TermStatus;
  hasData: boolean;
  participatingStudents: number | null;
  average: number | null;
  passRate: number | null;
  isFrozen: boolean;
  methodVersion: number | null;
  note: string | null;
  outcomeVersionNos: number[];
  outcomeVersionChanged: boolean;
  outcomes: TermOutcomeValue[];
}
export interface ComparisonOutcome { outcomeId: string; code: string; versionNo: number; description: string; displayOrder: number; }
export interface OutcomeDefinitionChange { code: string; versions: Array<{ versionNo: number; description: string | null }>; }
export interface TermComparisonResponse {
  catalogCourseId: string;
  courseCode: string;
  courseName: string;
  departmentName: string;
  terms: TermComparisonRow[];
  outcomes: ComparisonOutcome[];
  hasMultipleOutcomeVersions: boolean;
  definitionChanges: OutcomeDefinitionChange[];
  canCompare: boolean;
  message: string | null;
}

export interface QuestionBankFilters { search: string; catalogCourseId: string; outcomeId: string; difficultyLevel: number | null; page: number; pageSize: number; }
export interface QuestionBankItemOutcome { outcomeId: string; code: string; description: string; versionNo: number; sharePercent: number; }
export interface QuestionUsage {
  questionId: string;
  courseId: string;
  examId: string;
  termName: string;
  examType: ExamType;
  examDate: string | null;
  questionNumber: number;
  correctRate: number | null;
  difficulty: number | null;
  difficultyLevel: number | null;
  discrimination: number | null;
  isCancelled: boolean;
}
export interface QuestionBankItem {
  questionId: string;
  catalogCourseId: string;
  courseCode: string;
  courseName: string;
  courseId: string;
  examId: string;
  academicYear: string;
  season: TermSeason;
  termName: string;
  examType: ExamType;
  examDate: string | null;
  questionNumber: number;
  text: string | null;
  hasText: boolean;
  options: Array<{ label: string; text: string }>;
  points: number;
  outcomes: QuestionBankItemOutcome[];
  participatingCount: number | null;
  successRate: number | null;
  correctRate: number | null;
  difficulty: number | null;
  difficultyLevel: number | null;
  discrimination: number | null;
  discriminationNote: string | null;
  isCancelled: boolean;
  cancelledBooklets: string[];
  history: QuestionUsage[];
}
export interface QuestionBankCourse { catalogCourseId: string; code: string; name: string; }
export interface QuestionBankOutcome { outcomeId: string; catalogCourseId: string; code: string; description: string; versionNo: number; }
export interface QuestionBankResponse {
  items: QuestionBankItem[];
  totalCount: number;
  page: number;
  pageSize: number;
  courses: QuestionBankCourse[];
  outcomes: QuestionBankOutcome[];
}
export interface ReportStudentOption { studentNumber: string; studentName: string; }
export interface StudentExamLine {
  examId: string;
  examType: ExamType;
  examTypeName: string;
  examDate: string | null;
  status: string;
  score: number | null;
}
export interface StudentComponentLine { component: ExamType; componentName: string; weight: number; score: number | null; }
export interface StudentOutcomeLine {
  outcomeId: string;
  code: string;
  versionNo: number;
  description: string;
  successRate: number | null;
  earnedPoints: number;
  distributedPoints: number;
  status: string;
}
export interface StudentReport {
  courseId: string;
  courseCode: string;
  courseName: string;
  termName: string;
  studentNumber: string;
  studentName: string;
  exams: StudentExamLine[];
  term: TermStudent | null;
  components: StudentComponentLine[];
  termMessage: string | null;
  isFrozen: boolean;
  freezeNotice: string | null;
  outcomeSuccessThreshold: number;
  outcomes: StudentOutcomeLine[];
}
export interface OutcomeMeasuringQuestion {
  examId: string;
  examType: ExamType;
  examTypeName: string;
  questionNumber: number;
  points: number;
  sharePercent: number;
  isExcluded: boolean;
  successRate: number | null;
}
export interface CourseOutcomeLine extends StudentOutcomeLine { questions: OutcomeMeasuringQuestion[]; }
export interface CourseOutcomeReport {
  courseId: string;
  courseCode: string;
  courseName: string;
  termName: string;
  outcomeSuccessThreshold: number;
  outcomes: CourseOutcomeLine[];
  notice: string | null;
}
export interface SampleAnswer {
  questionNumber: number;
  studentAnswer: string | null;
  correctAnswer: string | null;
  points: number | null;
  maximumPoints: number | null;
  note: string | null;
}
export interface SamplePaper {
  level: string;
  studentNumber: string;
  studentName: string;
  bookletCode: string | null;
  score: number;
  answers: SampleAnswer[];
}
export interface SamplePapers {
  examId: string;
  courseId: string;
  courseCode: string;
  courseName: string;
  examType: ExamType;
  examTypeName: string;
  examDate: string | null;
  papers: SamplePaper[];
  message: string | null;
  perGroup: number;
  warning: string | null;
}
export interface CourseSummaryLine {
  courseId: string;
  courseCode: string;
  courseName: string;
  studentCount: number;
  participatingStudents: number | null;
  average: number | null;
  passedCount: number | null;
  passRate: number | null;
  isComplete: boolean;
  completionStatus: string;
  isFrozen: boolean;
  note: string | null;
}
export interface ReportTotals {
  courseCount: number;
  completedCourseCount: number;
  studentCount: number;
  participatingStudents: number;
  average: number | null;
  passedCount: number;
  passRate: number | null;
}
export interface DepartmentReport {
  departmentId: string;
  departmentName: string;
  facultyName: string;
  termId: string;
  termName: string;
  termStatus: TermStatus;
  courses: CourseSummaryLine[];
  totals: ReportTotals;
  submittedCourseCount: number;
  totalCourseCount: number;
}
export interface DepartmentSummaryLine { departmentId: string; departmentName: string; totals: ReportTotals; }
export interface FacultyReport {
  facultyId: string;
  facultyName: string;
  termId: string;
  termName: string;
  termStatus: TermStatus;
  departments: DepartmentSummaryLine[];
  totals: ReportTotals;
  submittedCourseCount: number;
  totalCourseCount: number;
}
export interface OutcomeTermComparisonLine {
  outcomeId: string;
  code: string;
  versionNo: number;
  description: string;
  previousSuccessRate: number | null;
  currentSuccessRate: number | null;
}
export interface PreviousTermEvaluation {
  courseId: string;
  termName: string;
  measures: string | null;
  outcomes: OutcomeTermComparisonLine[];
}
export interface CourseEvaluation {
  courseId: string;
  termName: string;
  evaluation: string | null;
  measures: string | null;
  isLocked: boolean;
  canEdit: boolean;
  previous: PreviousTermEvaluation | null;
}
export interface SaveCourseEvaluationInput { evaluation: string | null; measures: string | null; }
export interface CourseEvaluationLine {
  courseId: string;
  courseCode: string;
  courseName: string;
  instructors: string[];
  completedExamCount: number;
  termEvaluationAvailable: boolean;
  isFrozen: boolean;
  weightedAverage: number | null;
  successRate: number | null;
  status: string;
  reportStatus: ReportSubmissionStatus;
  submittedAt: string | null;
  canReview: boolean;
}
export interface DepartmentEvaluation { departmentId: string; departmentName: string; termId: string; termName: string; courses: CourseEvaluationLine[]; }
export interface OutcomeSuggestion { questionNumber: number; outcomeCodes: string[]; confidence: number; reason: string; }
export interface OutcomeSuggestionStatus { isConfigured: boolean; model: string | null; hasQuestionPaper: boolean; message: string | null; }
export interface OutcomeSuggestionResult { model: string; suggestions: OutcomeSuggestion[]; unmatchedQuestionCount: number; warning: string | null; }
export type CommentarySource = 'Manual' | 'Ai' | 'AiEdited';
export interface CommentarySuggestion { questionNumbers: number[]; outcomeCodes: string[]; rate: number | null; text: string; }
export interface ExamCommentary {
  text: string;
  suggestions: CommentarySuggestion[];
  source: CommentarySource;
  model: string | null;
  createdByName: string;
  approvedByName: string;
  createdAt: string;
  approvedAt: string;
}
export interface ExamCommentaryState {
  examCompleted: boolean;
  canEdit: boolean;
  aiConfigured: boolean;
  aiModel: string | null;
  aiMessage: string | null;
  saved: ExamCommentary | null;
}
export interface CommentaryDraft { draftId: string; model: string; text: string; suggestions: CommentarySuggestion[]; }
export interface TermCommentaryState {
  canEdit: boolean;
  isFrozen: boolean;
  aiConfigured: boolean;
  aiModel: string | null;
  aiMessage: string | null;
  saved: ExamCommentary | null;
}

export type SystemAccountRole = 'Dean' | 'DepartmentHead';
export interface SystemUser { id: string; username: string; displayName: string; isActive: boolean; mustChangePassword: boolean; roles: string[]; }
export interface SystemPersonRef { userId: string; displayName: string; }
export interface SystemDepartment { id: string; name: string; heads: SystemPersonRef[]; }
export interface SystemFaculty { id: string; name: string; deans: SystemPersonRef[]; departments: SystemDepartment[]; }
export interface SystemOrganization { faculties: SystemFaculty[]; }
export interface CreateSystemAccountPayload { firstName: string; lastName: string; username: string; personnelNumber?: string; role: SystemAccountRole; facultyId?: string; departmentId?: string; }
export interface SystemAccountResult { user: ManagedUser; temporaryPassword: string; }
export interface TechnicalSettings { provider: string | null; model: string; fallbackModel: string | null; keyConfigured: boolean; }
export interface AiConnectionTest { success: boolean; model: string; elapsedMilliseconds: number; message: string; }
export interface TourPreferences { tourDisabled: boolean; completedTours: string[]; }
