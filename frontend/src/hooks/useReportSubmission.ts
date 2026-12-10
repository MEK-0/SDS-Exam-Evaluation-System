/* Rapor gönderim durumunu ve gönder/geri çek/revizyon/kabul işlemlerini TanStack Query ile sunar. */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { acceptReport, getPendingReviewCount, getReportSubmission, requestReportRevision, submitReport, withdrawReport } from '../services/reportSubmissionApi';

export function useReportSubmission(courseId: string, enabled = true) {
  return useQuery({ queryKey: ['report-submission', courseId], queryFn: () => getReportSubmission(courseId), enabled: enabled && Boolean(courseId), retry: false });
}

export function usePendingReviewCount(enabled: boolean) {
  return useQuery({ queryKey: ['report-submissions', 'pending-count'], queryFn: getPendingReviewCount, enabled, retry: false });
}

function useInvalidateReportState() {
  const queryClient = useQueryClient();
  return () => Promise.all([
    queryClient.invalidateQueries({ queryKey: ['report-submission'] }),
    queryClient.invalidateQueries({ queryKey: ['report-submissions'] }),
    queryClient.invalidateQueries({ queryKey: ['courses'] }),
    queryClient.invalidateQueries({ queryKey: ['management'] }),
  ]);
}

export function useSubmitReport(courseId: string) {
  const invalidate = useInvalidateReportState();
  return useMutation({ mutationFn: () => submitReport(courseId), onSuccess: invalidate });
}

export function useWithdrawReport(courseId: string) {
  const invalidate = useInvalidateReportState();
  return useMutation({ mutationFn: () => withdrawReport(courseId), onSuccess: invalidate });
}

export function useReviewReport() {
  const invalidate = useInvalidateReportState();
  const requestRevision = useMutation({ mutationFn: (input: { courseId: string; note: string }) => requestReportRevision(input.courseId, input.note), onSuccess: invalidate });
  const accept = useMutation({ mutationFn: (courseId: string) => acceptReport(courseId), onSuccess: invalidate });
  return { requestRevision, accept };
}
