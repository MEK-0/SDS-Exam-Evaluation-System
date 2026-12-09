/* Sınav taslağı API çağrılarını sunar. */
import { apiClient } from './apiClient';
import type { CancellationSuggestionsResponse, ApiResponse, AnswerKey, Exam, EvaluationType, ExamType, ImportPreview, OpticalRecord, UpdateAnswerKeyInput, AnswerKeyBooklet, MatchingResponse, GradesResponse, ProjectGradeImportResponse, LearningOutcome, LearningOutcomePage, AnalysisResponse, OpenEndedSettings, OpenEndedGradeImportResponse, TermAnalysisResponse, AnswerKeyVersion, SaveOpenEndedSettingsInput, QuestionScoreSheet, SaveQuestionScoresInput, DownloadedReport, ReportDownloadParams, ExamReportInfo, ReportFormat, ReportTarget, SaveExamReportInfoInput } from '../types/api';
import { readServerMessage } from './apiError';
import { readFileName } from './contentDisposition';

export async function getExams(courseId: string): Promise<Exam[]> { const response = await apiClient.get<ApiResponse<Exam[]>>(`/courses/${courseId}/exams`); return response.data.data ?? []; }
export async function createExam(courseId: string, input: { examType: ExamType; evaluationType: EvaluationType }): Promise<Exam> { const response = await apiClient.post<ApiResponse<Exam>>(`/courses/${courseId}/exams`, input); if (!response.data.data) throw new Error(response.data.message ?? 'Sınav oluşturulamadı.'); return response.data.data; }
export async function deleteExam(examId: string): Promise<void> {
  const response = await apiClient.delete<ApiResponse<object>>(`/exams/${examId}`);
  if (!response.data.success) throw new Error(response.data.message ?? 'Sınav silinemedi.');
}

export async function uploadExamFiles(examId: string, opticalFile: File, classListFiles: File[], confirmGradeRemoval = false): Promise<ImportPreview> {
  const formData = new FormData();
  formData.append('opticalFile', opticalFile);
  classListFiles.forEach(file => formData.append('classListFiles', file));
  if (confirmGradeRemoval) formData.append('confirmGradeRemoval', 'true');
  const response = await apiClient.post<ApiResponse<ImportPreview>>(`/exams/${examId}/files`, formData, { headers: { 'Content-Type': 'multipart/form-data' } });
  if (!response.data.data) throw new Error(response.data.message ?? 'Dosyalar işlenemedi.');
  return response.data.data;
}
export async function removeImportFile(examId: string, fileType: 'optical' | 'classList', fileName?: string, confirmGradeRemoval = false): Promise<void> {
  const params = { fileType, fileName, confirmGradeRemoval: confirmGradeRemoval ? true : undefined };
  await apiClient.delete(`/exams/${examId}/files`, { params });
}
export async function getImportPreview(examId: string): Promise<ImportPreview> { const response = await apiClient.get<ApiResponse<ImportPreview>>(`/exams/${examId}/import-preview`); if (!response.data.data) throw new Error(response.data.message ?? 'Import önizlemesi bulunamadı.'); return response.data.data; }
export async function getAnswerKey(examId: string): Promise<AnswerKey> { const response = await apiClient.get<ApiResponse<AnswerKey>>(`/exams/${examId}/answer-key`); if (!response.data.data) throw new Error(response.data.message ?? 'Cevap anahtarı alınamadı.'); return response.data.data; }
export async function updateAnswerKey(examId: string, input: UpdateAnswerKeyInput): Promise<AnswerKey> { const response = await apiClient.put<ApiResponse<AnswerKey>>(`/exams/${examId}/answer-key`, input); if (!response.data.data) throw new Error(response.data.message ?? 'Cevap anahtarı kaydedilemedi.'); return response.data.data; }
export async function getOpticalRecords(examId: string): Promise<OpticalRecord[]> { const response = await apiClient.get<ApiResponse<OpticalRecord[]>>(`/exams/${examId}/optical-records`); return response.data.data ?? []; }
export async function getBooklets(examId: string): Promise<AnswerKeyBooklet[]> { const response = await apiClient.get<ApiResponse<AnswerKeyBooklet[]>>(`/exams/${examId}/booklets`); return response.data.data ?? []; }
export async function getMatching(examId: string): Promise<MatchingResponse> { const response = await apiClient.get<ApiResponse<MatchingResponse>>(`/exams/${examId}/matching`); if (!response.data.data) throw new Error(response.data.message ?? 'Eşleştirme verileri alınamadı.'); return response.data.data; }
export async function runMatching(examId: string): Promise<MatchingResponse> { const response = await apiClient.post<ApiResponse<MatchingResponse>>(`/exams/${examId}/matching/run`); if (!response.data.data) throw new Error(response.data.message ?? 'Otomatik eşleştirme çalıştırılamadı.'); return response.data.data; }
export async function createManualMatch(examId: string, importedStudentId: string, opticalExamRecordId: string): Promise<MatchingResponse> { const response = await apiClient.put<ApiResponse<MatchingResponse>>(`/exams/${examId}/matching/manual`, { importedStudentId, opticalExamRecordId }); if (!response.data.data) throw new Error(response.data.message ?? 'Manuel eşleştirme kaydedilemedi.'); return response.data.data; }
export async function markStudentAbsent(examId: string, importedStudentId: string): Promise<MatchingResponse> { const response = await apiClient.put<ApiResponse<MatchingResponse>>(`/exams/${examId}/matching/absent`, { importedStudentId }); if (!response.data.data) throw new Error(response.data.message ?? 'Öğrenci durumu kaydedilemedi.'); return response.data.data; }
export async function ignoreOpticalRecord(examId: string, opticalExamRecordId: string): Promise<MatchingResponse> { const response = await apiClient.put<ApiResponse<MatchingResponse>>(`/exams/${examId}/matching/ignore-optical`, { opticalExamRecordId }); if (!response.data.data) throw new Error(response.data.message ?? 'Optik kaydı eşleştirme dışında bırakılamadı.'); return response.data.data; }
export async function removeManualMatch(examId: string, matchId: string): Promise<MatchingResponse> { const response = await apiClient.delete<ApiResponse<MatchingResponse>>(`/exams/${examId}/matching/manual/${matchId}`); if (!response.data.data) throw new Error(response.data.message ?? 'Manuel eşleştirme kaldırılamadı.'); return response.data.data; }
export async function confirmMatching(examId: string): Promise<MatchingResponse> { const response = await apiClient.post<ApiResponse<MatchingResponse>>(`/exams/${examId}/matching/confirm`); if (!response.data.data) throw new Error(response.data.message ?? 'Eşleştirme onaylanamadı.'); return response.data.data; }
export async function getGrades(examId: string): Promise<GradesResponse> { const response = await apiClient.get<ApiResponse<GradesResponse>>(`/exams/${examId}/grades`); if (!response.data.data) throw new Error(response.data.message ?? 'Notlar alınamadı.'); return response.data.data; }
export async function calculateGrades(examId: string): Promise<GradesResponse> { const response = await apiClient.post<ApiResponse<GradesResponse>>(`/exams/${examId}/grades/calculate`); if (!response.data.data) throw new Error(response.data.message ?? 'Notlar hesaplanamadı.'); return response.data.data; }
export async function updateGrade(examId: string, studentId: string, adjustedScore: number, reason: string): Promise<GradesResponse> { const response = await apiClient.put<ApiResponse<GradesResponse>>(`/exams/${examId}/grades/${studentId}`, { adjustedScore, reason }); if (!response.data.data) throw new Error(response.data.message ?? 'Not güncellenemedi.'); return response.data.data; }
export async function addBonus(examId: string, importedStudentIds: string[], amount: number, idempotencyKey: string, reason: string): Promise<GradesResponse> { const response = await apiClient.post<ApiResponse<GradesResponse>>(`/exams/${examId}/grades/bonus`, { importedStudentIds, amount, idempotencyKey, reason }); if (!response.data.data) throw new Error(response.data.message ?? 'Bonus uygulanamadı.'); return response.data.data; }
export async function importProjectGrades(examId: string, file: File): Promise<ProjectGradeImportResponse> { const formData = new FormData(); formData.append('file', file); const response = await apiClient.post<ApiResponse<ProjectGradeImportResponse>>(`/exams/${examId}/grades/project-import`, formData, { headers: { 'Content-Type': 'multipart/form-data' } }); if (!response.data.data) throw new Error(response.data.message ?? 'Proje notları yüklenemedi.'); return response.data.data; }
export async function getLearningOutcomes(courseId: string): Promise<LearningOutcome[]> { const response = await apiClient.get<ApiResponse<LearningOutcome[]>>(`/courses/${courseId}/learning-outcomes`); return response.data.data ?? []; }
export async function createLearningOutcome(courseId: string, description: string): Promise<LearningOutcome> { const response = await apiClient.post<ApiResponse<LearningOutcome>>(`/courses/${courseId}/learning-outcomes`, { description }); if (!response.data.data) throw new Error(response.data.message ?? 'Öğrenme çıktısı eklenemedi.'); return response.data.data; }
export async function getLearningOutcomePage(examId: string): Promise<LearningOutcomePage> { const response = await apiClient.get<ApiResponse<LearningOutcomePage>>(`/exams/${examId}/learning-outcomes`); if (!response.data.data) throw new Error(response.data.message ?? 'Öğrenme çıktıları alınamadı.'); return response.data.data; }
export async function saveBookletMappings(examId: string, mappings: LearningOutcomePage['bookletMappings']): Promise<LearningOutcomePage> { const response = await apiClient.put<ApiResponse<LearningOutcomePage>>(`/exams/${examId}/question-mappings`, { mappings }); if (!response.data.data) throw new Error(response.data.message ?? 'Kitapçık eşleştirmeleri kaydedilemedi.'); return response.data.data; }
export async function saveOutcomeMappings(examId: string, mappings: LearningOutcomePage['questionMappings']): Promise<LearningOutcomePage> { const response = await apiClient.put<ApiResponse<LearningOutcomePage>>(`/exams/${examId}/learning-outcome-mappings`, { mappings }); if (!response.data.data) throw new Error(response.data.message ?? 'Öğrenme çıktısı ilişkileri kaydedilemedi.'); return response.data.data; }
export async function completeExam(examId: string, bookletMappings: LearningOutcomePage['bookletMappings'], outcomeMappings: LearningOutcomePage['questionMappings']): Promise<LearningOutcomePage> { const response = await apiClient.post<ApiResponse<LearningOutcomePage>>(`/exams/${examId}/complete`, { bookletMappings: { mappings: bookletMappings }, learningOutcomeMappings: { mappings: outcomeMappings } }); if (!response.data.data) throw new Error(response.data.message ?? 'Sınav tamamlanamadı.'); return response.data.data; }
export async function getAnalysis(examId: string, studentId?: string): Promise<AnalysisResponse> { const response = await apiClient.get<ApiResponse<AnalysisResponse>>(`/exams/${examId}/analysis`, { params: studentId ? { studentId } : undefined }); if (!response.data.data) throw new Error(response.data.message ?? 'Analiz verileri alınamadı.'); return response.data.data; }
export async function getTermAnalysis(courseId: string): Promise<TermAnalysisResponse> { const response = await apiClient.get<ApiResponse<TermAnalysisResponse>>(`/courses/${courseId}/term-analysis`); if (!response.data.data) throw new Error(response.data.message ?? 'Dönem analizi alınamadı.'); return response.data.data; }
export async function uploadOpenEndedClassList(examId: string, files: File[], confirmGradeRemoval = false): Promise<ImportPreview> {
  const formData = new FormData();
  files.forEach(file => formData.append('classListFiles', file));
  if (confirmGradeRemoval) formData.append('confirmGradeRemoval', 'true');
  const response = await apiClient.post<ApiResponse<ImportPreview>>(`/exams/${examId}/open-ended/class-list`, formData, { headers: { 'Content-Type': 'multipart/form-data' } });
  if (!response.data.data) throw new Error(response.data.message ?? 'Sınıf listesi yüklenemedi.');
  return response.data.data;
}
export async function getOpenEndedSettings(examId: string): Promise<OpenEndedSettings> { const response = await apiClient.get<ApiResponse<OpenEndedSettings>>(`/exams/${examId}/open-ended/settings`); if (!response.data.data) throw new Error(response.data.message ?? 'Sınav ayarları alınamadı.'); return response.data.data; }
export async function saveOpenEndedSettings(examId: string, input: SaveOpenEndedSettingsInput): Promise<OpenEndedSettings> {
  const response = await apiClient.put<ApiResponse<OpenEndedSettings>>(`/exams/${examId}/open-ended/settings`, input);
  if (!response.data.data) throw new Error(response.data.message ?? 'Sınav ayarları kaydedilemedi.');
  return response.data.data;
}
export async function saveOpenEndedGrade(examId: string, studentId: string, rawScore: number | null, isAbsent: boolean, reason: string, confirmScoreRemoval?: boolean): Promise<GradesResponse> { const response = await apiClient.put<ApiResponse<GradesResponse>>(`/exams/${examId}/open-ended/grades/${studentId}`, { rawScore, isAbsent, reason, confirmScoreRemoval }); if (!response.data.data) throw new Error(response.data.message ?? 'Ham not kaydedilemedi.'); return response.data.data; }
export async function importOpenEndedGrades(examId: string, file: File): Promise<OpenEndedGradeImportResponse> { const formData = new FormData(); formData.append('file', file); const response = await apiClient.post<ApiResponse<OpenEndedGradeImportResponse>>(`/exams/${examId}/open-ended/grades/import`, formData, { headers: { 'Content-Type': 'multipart/form-data' } }); if (!response.data.data) throw new Error(response.data.message ?? 'Açık uçlu notları işlenemedi.'); return response.data.data; }

export async function getExam(examId: string): Promise<Exam> {
  const response = await apiClient.get<ApiResponse<Exam>>(`/exams/${examId}`);
  if (!response.data.data) throw new Error(response.data.message ?? 'Sınav bilgisi alınamadı.');
  return response.data.data;
}

export async function acceptSuggestion(examId: string, importedStudentId: string, opticalExamRecordId: string): Promise<MatchingResponse> {
  const response = await apiClient.put<ApiResponse<MatchingResponse>>(`/exams/${examId}/matching/suggestions/accept`, { importedStudentId, opticalExamRecordId });
  if (!response.data.data) throw new Error(response.data.message ?? 'Öneri onaylanamadı.');
  return response.data.data;
}

export async function acceptAbsentSuggestions(examId: string): Promise<MatchingResponse> {
  const response = await apiClient.put<ApiResponse<MatchingResponse>>(`/exams/${examId}/matching/suggestions/accept-absent`);
  if (!response.data.data) throw new Error(response.data.message ?? 'Girmedi önerileri onaylanamadı.');
  return response.data.data;
}

export async function applyReverseBookletMapping(examId: string, bookletCode: string): Promise<LearningOutcomePage> {
  const response = await apiClient.post<ApiResponse<LearningOutcomePage>>(`/exams/${examId}/question-mappings/reverse`, { bookletCode });
  if (!response.data.data) throw new Error(response.data.message ?? 'Ters sıra eşleştirmesi uygulanamadı.');
  return response.data.data;
}

export async function getCancellationSuggestions(examId: string): Promise<CancellationSuggestionsResponse> {
  const response = await apiClient.get<ApiResponse<CancellationSuggestionsResponse>>(`/exams/${examId}/cancellation-suggestions`);
  if (!response.data.data) throw new Error(response.data.message ?? 'İptal önerileri alınamadı.');
  return response.data.data;
}

export async function decideCancellationSuggestion(examId: string, suggestionId: string, decision: 'approve' | 'reject'): Promise<CancellationSuggestionsResponse> {
  const response = await apiClient.put<ApiResponse<CancellationSuggestionsResponse>>(`/exams/${examId}/cancellation-suggestions/${suggestionId}/${decision}`);
  if (!response.data.data) throw new Error(response.data.message ?? 'İptal önerisi kaydedilemedi.');
  return response.data.data;
}

export async function getAnswerKeyVersions(examId: string): Promise<AnswerKeyVersion[]> {
  const response = await apiClient.get<ApiResponse<AnswerKeyVersion[]>>(`/exams/${examId}/answer-key/versions`);
  if (!response.data.data) throw new Error(response.data.message ?? 'Cevap anahtarı sürüm geçmişi alınamadı.');
  return response.data.data;
}

export async function getQuestionScores(examId: string): Promise<QuestionScoreSheet> {
  const response = await apiClient.get<ApiResponse<QuestionScoreSheet>>(`/exams/${examId}/open-ended/question-scores`);
  if (!response.data.data) throw new Error(response.data.message ?? 'Soru puanları alınamadı.');
  return response.data.data;
}

export async function saveQuestionScores(examId: string, input: SaveQuestionScoresInput): Promise<QuestionScoreSheet> {
  const response = await apiClient.put<ApiResponse<QuestionScoreSheet>>(`/exams/${examId}/open-ended/question-scores`, input);
  if (!response.data.data) throw new Error(response.data.message ?? 'Soru puanları kaydedilemedi.');
  return response.data.data;
}

export async function downloadQuestionScoreTemplate(examId: string): Promise<Blob> {
  const response = await apiClient.get<Blob>(`/exams/${examId}/open-ended/question-scores/template`, { responseType: 'blob' });
  return response.data;
}

const REPORTS: Record<ReportTarget, { path: (id: string) => string; fallbackName: string }> = {
  analysis: { path: id => `/exams/${id}/analysis/export`, fallbackName: 'sinav-analiz-raporu' },
  grades: { path: id => `/exams/${id}/grades/export`, fallbackName: 'not-listesi' },
  term: { path: id => `/courses/${id}/term-analysis/export`, fallbackName: 'donem-degerlendirme' },
  comparison: { path: id => `/catalog/courses/${id}/term-comparison/export`, fallbackName: 'donem-karsilastirma' },
  student: { path: id => `/courses/${id}/reports/student/export`, fallbackName: 'ogrenci-raporu' },
  outcomes: { path: id => `/courses/${id}/reports/outcomes/export`, fallbackName: 'ogrenme-ciktisi-raporu' },
  samplePapers: { path: id => `/exams/${id}/reports/sample-papers/export`, fallbackName: 'ornek-kagitlar' },
  samplePapersOptical: { path: id => `/exams/${id}/reports/sample-papers/optical-export`, fallbackName: 'ornek-kagitlar-optik' },
  department: { path: id => `/reports/departments/${id}/export`, fallbackName: 'bolum-raporu' },
  faculty: { path: id => `/reports/faculties/${id}/export`, fallbackName: 'fakulte-raporu' },
  courseFile: { path: id => `/courses/${id}/course-file/export`, fallbackName: 'ders-degerlendirme-dosyasi' },
};

export async function downloadReport(target: ReportTarget, id: string, format: ReportFormat, params: ReportDownloadParams = {}): Promise<DownloadedReport> {
  const report = REPORTS[target];
  try {
    const response = await apiClient.get<Blob>(report.path(id), { params: { format, ...params }, responseType: 'blob' });
    const fileName = readFileName(response.headers['content-disposition']) ?? `${report.fallbackName}.${format}`;
    return { blob: response.data, fileName };
  } catch (error) {
    throw new Error(readServerMessage(error, 'Dosya indirilemedi.'));
  }
}

export async function getExamReportInfo(examId: string): Promise<ExamReportInfo> {
  try {
    const response = await apiClient.get<ApiResponse<ExamReportInfo>>(`/exams/${examId}/report-info`);
    if (!response.data.data) throw new Error(response.data.message ?? 'Rapor bilgileri alınamadı.');
    return response.data.data;
  } catch (error) {
    throw new Error(readServerMessage(error, 'Rapor bilgileri alınamadı.'));
  }
}

export async function saveExamReportInfo(examId: string, input: SaveExamReportInfoInput): Promise<ExamReportInfo> {
  try {
    const response = await apiClient.put<ApiResponse<ExamReportInfo>>(`/exams/${examId}/report-info`, input);
    if (!response.data.data) throw new Error(response.data.message ?? 'Rapor bilgileri kaydedilemedi.');
    return response.data.data;
  } catch (error) {
    throw new Error(readServerMessage(error, 'Rapor bilgileri kaydedilemedi.'));
  }
}
