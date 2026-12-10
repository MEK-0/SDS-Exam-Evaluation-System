// Ders, örnek kâğıt, kurum raporu ve ders değerlendirme sorgularını TanStack Query ile sunar.
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import * as reportApi from '../services/reportApi';
import type { SaveCourseEvaluationInput } from '../types/api';

export function useReportStudents(courseId: string) {
  return useQuery({
    queryKey: ['courses', courseId, 'reports', 'students'],
    queryFn: () => reportApi.getReportStudents(courseId),
    enabled: Boolean(courseId),
    retry: false,
  });
}

export function useStudentReport(courseId: string, studentNumber: string) {
  return useQuery({
    queryKey: ['courses', courseId, 'reports', 'student', studentNumber],
    queryFn: () => reportApi.getStudentReport(courseId, studentNumber),
    enabled: Boolean(courseId) && Boolean(studentNumber),
    retry: false,
  });
}

export function useOutcomeReport(courseId: string) {
  return useQuery({
    queryKey: ['courses', courseId, 'reports', 'outcomes'],
    queryFn: () => reportApi.getOutcomeReport(courseId),
    enabled: Boolean(courseId),
    retry: false,
  });
}

export function useSamplePapers(examId: string, perGroup: number) {
  return useQuery({
    queryKey: ['exams', examId, 'sample-papers', perGroup],
    queryFn: () => reportApi.getSamplePapers(examId, perGroup),
    placeholderData: previous => previous,
    enabled: Boolean(examId),
    retry: false,
  });
}

export function useDepartmentReport(departmentId: string, termId: string) {
  return useQuery({
    queryKey: ['reports', 'departments', departmentId, termId],
    queryFn: () => reportApi.getDepartmentReport(departmentId, termId),
    enabled: Boolean(departmentId) && Boolean(termId),
    retry: false,
  });
}

export function useFacultyReport(facultyId: string, termId: string) {
  return useQuery({
    queryKey: ['reports', 'faculties', facultyId, termId],
    queryFn: () => reportApi.getFacultyReport(facultyId, termId),
    enabled: Boolean(facultyId) && Boolean(termId),
    retry: false,
  });
}

export function useCourseEvaluation(courseId: string) {
  return useQuery({
    queryKey: ['courses', courseId, 'evaluation'],
    queryFn: () => reportApi.getCourseEvaluation(courseId),
    enabled: Boolean(courseId),
    retry: false,
  });
}

export function useSaveCourseEvaluation(courseId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: SaveCourseEvaluationInput) => reportApi.saveCourseEvaluation(courseId, input),
    onSuccess: data => {
      queryClient.setQueryData(['courses', courseId, 'evaluation'], data);
      void queryClient.invalidateQueries({ queryKey: ['courses', courseId, 'evaluation'] });
    },
  });
}

export function useDepartmentEvaluation(departmentId: string, termId: string) {
  return useQuery({
    queryKey: ['management', 'departments', departmentId, 'course-evaluations', termId],
    queryFn: () => reportApi.getDepartmentEvaluation(departmentId, termId),
    enabled: Boolean(departmentId) && Boolean(termId),
    retry: false,
  });
}

export function useDownloadDepartmentEvaluation() {
  return useMutation({
    mutationFn: (input: { departmentId: string; termId: string; courseId?: string }) =>
      reportApi.downloadDepartmentEvaluation(input.departmentId, input.termId, input.courseId),
  });
}
