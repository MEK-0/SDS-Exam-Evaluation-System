/* Sınav taslaklarını TanStack Query ile sunar. */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { decideCancellationSuggestion, getCancellationSuggestions, acceptAbsentSuggestions, applyReverseBookletMapping, acceptSuggestion, addBonus, calculateGrades, completeExam, confirmMatching, createExam, createLearningOutcome, deleteExam, createManualMatch, downloadReport, getExamReportInfo, saveExamReportInfo, getAnalysis, getAnswerKey, getExam, getExams, getGrades, getImportPreview, getLearningOutcomePage, getLearningOutcomes, getMatching, getOpticalRecords, getTermAnalysis, ignoreOpticalRecord, importOpenEndedGrades, importProjectGrades, markStudentAbsent, removeImportFile, removeManualMatch, runMatching, saveBookletMappings, saveOpenEndedGrade, saveOpenEndedSettings, saveOutcomeMappings, updateAnswerKey, updateGrade, uploadExamFiles, uploadOpenEndedClassList, getOpenEndedSettings, getAnswerKeyVersions, getQuestionScores, saveQuestionScores, downloadQuestionScoreTemplate } from '../services/examApi';
import type { EvaluationType, ExamType, LearningOutcomePage, UpdateAnswerKeyInput, SaveOpenEndedSettingsInput, SaveQuestionScoresInput, ReportFormat, ReportTarget, ReportDownloadParams, SaveExamReportInfoInput } from '../types/api';

export function useExams(courseId: string) { return useQuery({ queryKey: ['courses', courseId, 'exams'], queryFn: () => getExams(courseId), enabled: Boolean(courseId), retry: false }); }
export function useCreateExam(courseId: string) { const queryClient = useQueryClient(); return useMutation({ mutationFn: (input: { examType: ExamType; evaluationType: EvaluationType }) => createExam(courseId, input), onSuccess: () => queryClient.invalidateQueries({ queryKey: ['courses', courseId, 'exams'] }) }); }
export function useDeleteExam(courseId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (examId: string) => deleteExam(examId),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['courses', courseId] }),
  });
}
export function useImportPreview(examId: string) { return useQuery({ queryKey: ['exams', examId, 'import-preview'], queryFn: () => getImportPreview(examId), enabled: Boolean(examId), retry: false }); }
export function useUploadExamFiles(examId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: { opticalFile: File; classListFiles: File[]; confirmGradeRemoval?: boolean }) => input.confirmGradeRemoval
      ? uploadExamFiles(examId, input.opticalFile, input.classListFiles, true)
      : uploadExamFiles(examId, input.opticalFile, input.classListFiles),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['exams', examId] }),
  });
}
export function useRemoveImportFile(examId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: { fileType: 'optical' | 'classList'; fileName?: string; confirmGradeRemoval?: boolean }) => removeImportFile(examId, input.fileType, input.fileName, input.confirmGradeRemoval),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['exams', examId] }),
  });
}
export function useAnswerKey(examId: string) { return useQuery({ queryKey: ['exams', examId, 'answer-key'], queryFn: () => getAnswerKey(examId), enabled: Boolean(examId), retry: false }); }
export function useOpticalRecords(examId: string) { return useQuery({ queryKey: ['exams', examId, 'optical-records'], queryFn: () => getOpticalRecords(examId), enabled: Boolean(examId), retry: false }); }
export function useUpdateAnswerKey(examId: string) { const queryClient = useQueryClient(); return useMutation({ mutationFn: (input: UpdateAnswerKeyInput) => updateAnswerKey(examId, input), onSuccess: () => queryClient.invalidateQueries({ queryKey: ['exams', examId] }) }); }
export function useMatching(examId: string) { return useQuery({ queryKey: ['exams', examId, 'matching'], queryFn: () => getMatching(examId), enabled: Boolean(examId), retry: false }); }
export function useRunMatching(examId: string) { const queryClient = useQueryClient(); return useMutation({ mutationFn: () => runMatching(examId), onSuccess: (data) => queryClient.setQueryData(['exams', examId, 'matching'], data) }); }
export function useCreateManualMatch(examId: string) { const queryClient = useQueryClient(); return useMutation({ mutationFn: (input: { importedStudentId: string; opticalExamRecordId: string }) => createManualMatch(examId, input.importedStudentId, input.opticalExamRecordId), onSuccess: (data) => queryClient.setQueryData(['exams', examId, 'matching'], data) }); }
export function useMarkStudentAbsent(examId: string) { const queryClient = useQueryClient(); return useMutation({ mutationFn: (importedStudentId: string) => markStudentAbsent(examId, importedStudentId), onSuccess: (data) => queryClient.setQueryData(['exams', examId, 'matching'], data) }); }
export function useIgnoreOpticalRecord(examId: string) { const queryClient = useQueryClient(); return useMutation({ mutationFn: (opticalExamRecordId: string) => ignoreOpticalRecord(examId, opticalExamRecordId), onSuccess: (data) => queryClient.setQueryData(['exams', examId, 'matching'], data) }); }
export function useRemoveManualMatch(examId: string) { const queryClient = useQueryClient(); return useMutation({ mutationFn: (matchId: string) => removeManualMatch(examId, matchId), onSuccess: (data) => queryClient.setQueryData(['exams', examId, 'matching'], data) }); }
export function useConfirmMatching(examId: string) { const queryClient = useQueryClient(); return useMutation({ mutationFn: () => confirmMatching(examId), onSuccess: (data) => queryClient.setQueryData(['exams', examId, 'matching'], data) }); }
export function useGrades(examId: string) { return useQuery({ queryKey: ['exams', examId, 'grades'], queryFn: () => getGrades(examId), enabled: Boolean(examId), retry: false }); }
export function useCalculateGrades(examId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => calculateGrades(examId),
    onSuccess: data => {
      queryClient.setQueryData(['exams', examId, 'grades'], data);
      void queryClient.invalidateQueries({ queryKey: ['exams', examId, 'question-scores'] });
    },
  });
}
export function useUpdateGrade(examId: string) { const queryClient = useQueryClient(); return useMutation({ mutationFn: (input: { studentId: string; adjustedScore: number; reason: string }) => updateGrade(examId, input.studentId, input.adjustedScore, input.reason), onSuccess: data => queryClient.setQueryData(['exams', examId, 'grades'], data) }); }
export function useAddBonus(examId: string) { const queryClient = useQueryClient(); return useMutation({ mutationFn: (input: { importedStudentIds: string[]; amount: number; idempotencyKey: string; reason: string }) => addBonus(examId, input.importedStudentIds, input.amount, input.idempotencyKey, input.reason), onSuccess: data => queryClient.setQueryData(['exams', examId, 'grades'], data) }); }
export function useImportProjectGrades(examId: string) { const queryClient = useQueryClient(); return useMutation({ mutationFn: (file: File) => importProjectGrades(examId, file), onSuccess: data => queryClient.setQueryData(['exams', examId, 'grades'], data.grades) }); }
export function useLearningOutcomes(courseId: string) { return useQuery({ queryKey: ['courses', courseId, 'learning-outcomes'], queryFn: () => getLearningOutcomes(courseId), enabled: Boolean(courseId), retry: false }); }
export function useCreateLearningOutcome(courseId: string) { const queryClient = useQueryClient(); return useMutation({ mutationFn: (description: string) => createLearningOutcome(courseId, description), onSuccess: () => { queryClient.invalidateQueries({ queryKey: ['courses', courseId, 'learning-outcomes'] }); queryClient.invalidateQueries({ queryKey: ['exams'] }); } }); }
export function useLearningOutcomePage(examId: string) { return useQuery({ queryKey: ['exams', examId, 'learning-outcomes'], queryFn: () => getLearningOutcomePage(examId), enabled: Boolean(examId), retry: false }); }
export function useSaveBookletMappings(examId: string) { const queryClient = useQueryClient(); return useMutation({ mutationFn: (mappings: LearningOutcomePage['bookletMappings']) => saveBookletMappings(examId, mappings), onSuccess: data => queryClient.setQueryData(['exams', examId, 'learning-outcomes'], data) }); }
export function useSaveOutcomeMappings(examId: string) { const queryClient = useQueryClient(); return useMutation({ mutationFn: (mappings: LearningOutcomePage['questionMappings']) => saveOutcomeMappings(examId, mappings), onSuccess: data => queryClient.setQueryData(['exams', examId, 'learning-outcomes'], data) }); }
export function useCompleteExam(examId: string) { const queryClient = useQueryClient(); return useMutation({ mutationFn: (input: { bookletMappings: LearningOutcomePage['bookletMappings']; outcomeMappings: LearningOutcomePage['questionMappings'] }) => completeExam(examId, input.bookletMappings, input.outcomeMappings), onSuccess: data => { queryClient.setQueryData(['exams', examId, 'learning-outcomes'], data); void queryClient.invalidateQueries({ queryKey: ['exams', examId, 'detail'] }); void queryClient.invalidateQueries({ queryKey: ['exams', examId, 'grades'] }); } }); }
export function useAnalysis(examId: string, studentId?: string) { return useQuery({ queryKey: ['exams', examId, 'analysis', studentId ?? null], queryFn: () => getAnalysis(examId, studentId), enabled: Boolean(examId), retry: false, placeholderData: (previous, previousQuery) => previousQuery?.queryKey[1] === examId ? previous : undefined }); }
export function useDownloadReport() {
  return useMutation({
    mutationFn: (input: { target: ReportTarget; id: string; format: ReportFormat; params?: ReportDownloadParams }) => input.params
      ? downloadReport(input.target, input.id, input.format, input.params)
      : downloadReport(input.target, input.id, input.format),
  });
}
export function useExamReportInfo(examId: string) {
  return useQuery({ queryKey: ['exams', examId, 'report-info'], queryFn: () => getExamReportInfo(examId), enabled: Boolean(examId), retry: false });
}
export function useSaveExamReportInfo(examId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: SaveExamReportInfoInput) => saveExamReportInfo(examId, input),
    onSuccess: data => {
      queryClient.setQueryData(['exams', examId, 'report-info'], data);
      void queryClient.invalidateQueries({ queryKey: ['exams', examId, 'report-info'] });
    },
  });
}
export function useTermAnalysis(courseId: string) { return useQuery({ queryKey: ['courses', courseId, 'term-analysis'], queryFn: () => getTermAnalysis(courseId), enabled: Boolean(courseId), retry: false }); }
export function useUploadOpenEndedClassList(examId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: { files: File[]; confirmGradeRemoval?: boolean }) => uploadOpenEndedClassList(examId, input.files, input.confirmGradeRemoval),
    onSuccess: data => {
      queryClient.setQueryData(['exams', examId, 'import-preview'], data);
      void queryClient.invalidateQueries({ queryKey: ['exams', examId, 'grades'] });
      void queryClient.invalidateQueries({ queryKey: ['exams', examId, 'question-scores'] });
    },
  });
}
export function useOpenEndedSettings(examId: string) { return useQuery({ queryKey: ['exams', examId, 'open-ended-settings'], queryFn: () => getOpenEndedSettings(examId), enabled: Boolean(examId), retry: false }); }
export function useSaveOpenEndedSettings(examId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: SaveOpenEndedSettingsInput) => saveOpenEndedSettings(examId, input),
    onSuccess: data => {
      queryClient.setQueryData(['exams', examId, 'open-ended-settings'], data);
      void queryClient.invalidateQueries({ queryKey: ['exams', examId, 'grades'] });
      void queryClient.invalidateQueries({ queryKey: ['exams', examId, 'question-scores'] });
    },
  });
}
export function useSaveOpenEndedGrade(examId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: { studentId: string; rawScore: number | null; isAbsent: boolean; reason: string; confirmScoreRemoval?: boolean }) => input.confirmScoreRemoval
      ? saveOpenEndedGrade(examId, input.studentId, input.rawScore, input.isAbsent, input.reason, true)
      : saveOpenEndedGrade(examId, input.studentId, input.rawScore, input.isAbsent, input.reason),
    onSuccess: data => {
      queryClient.setQueryData(['exams', examId, 'grades'], data);
      void queryClient.invalidateQueries({ queryKey: ['exams', examId, 'question-scores'] });
    },
  });
}
export function useImportOpenEndedGrades(examId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (file: File) => importOpenEndedGrades(examId, file),
    onSuccess: data => {
      queryClient.setQueryData(['exams', examId, 'grades'], data.grades);
      void queryClient.invalidateQueries({ queryKey: ['exams', examId, 'question-scores'] });
    },
  });
}

export function useExam(examId: string) {
  return useQuery({ queryKey: ['exams', examId, 'detail'], queryFn: () => getExam(examId), enabled: Boolean(examId), retry: false });
}

export function useAcceptSuggestion(examId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: { importedStudentId: string; opticalExamRecordId: string }) => acceptSuggestion(examId, input.importedStudentId, input.opticalExamRecordId),
    onSuccess: (data) => {
      queryClient.setQueryData(['exams', examId, 'matching'], data);
      void queryClient.invalidateQueries({ queryKey: ['exams', examId, 'matching'] });
    },
  });
}

export function useAcceptAbsentSuggestions(examId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => acceptAbsentSuggestions(examId),
    onSuccess: (data) => {
      queryClient.setQueryData(['exams', examId, 'matching'], data);
      void queryClient.invalidateQueries({ queryKey: ['exams', examId, 'matching'] });
    },
  });
}

export function useApplyReverseMapping(examId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (bookletCode: string) => applyReverseBookletMapping(examId, bookletCode),
    onSuccess: data => queryClient.setQueryData(['exams', examId, 'learning-outcomes'], data),
  });
}

export function useCancellationSuggestions(examId: string) {
  return useQuery({ queryKey: ['exams', examId, 'cancellation-suggestions'], queryFn: () => getCancellationSuggestions(examId), enabled: Boolean(examId), retry: false });
}

export function useDecideCancellationSuggestion(examId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: { suggestionId: string; decision: 'approve' | 'reject' }) => decideCancellationSuggestion(examId, input.suggestionId, input.decision),
    onSuccess: data => {
      queryClient.setQueryData(['exams', examId, 'cancellation-suggestions'], data);
      void queryClient.invalidateQueries({ queryKey: ['exams', examId] });
    },
  });
}

export function useAnswerKeyVersions(examId: string) {
  return useQuery({ queryKey: ['exams', examId, 'answer-key-versions'], queryFn: () => getAnswerKeyVersions(examId), enabled: Boolean(examId), retry: false });
}

export function useQuestionScores(examId: string) {
  return useQuery({ queryKey: ['exams', examId, 'question-scores'], queryFn: () => getQuestionScores(examId), enabled: Boolean(examId), retry: false });
}

export function useSaveQuestionScores(examId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: SaveQuestionScoresInput) => saveQuestionScores(examId, input),
    onSuccess: data => {
      queryClient.setQueryData(['exams', examId, 'question-scores'], data);
      void queryClient.invalidateQueries({ queryKey: ['exams', examId, 'grades'] });
    },
  });
}

export function useDownloadQuestionScoreTemplate(examId: string) {
  return useMutation({ mutationFn: () => downloadQuestionScoreTemplate(examId) });
}
