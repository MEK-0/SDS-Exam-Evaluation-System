// Sınav soru dosyalarını TanStack Query ile sunar.
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { aiParseQuestionPaper, approveQuestionPaper, deleteQuestionPaper, downloadQuestionPaper, getQuestionPaperPreview, getQuestionPapers, uploadQuestionPaper } from '../services/questionPaperApi';
import type { ApprovedQuestion } from '../types/api';

const listKey = (examId: string) => ['exams', examId, 'question-papers', 'list'];
const previewKey = (examId: string, paperId: string) => ['exams', examId, 'question-papers', 'preview', paperId];

export function useQuestionPapers(examId: string) {
  return useQuery({ queryKey: listKey(examId), queryFn: () => getQuestionPapers(examId), enabled: Boolean(examId), retry: false });
}

export function useQuestionPaperPreview(examId: string, paperId: string) {
  return useQuery({
    queryKey: previewKey(examId, paperId),
    queryFn: () => getQuestionPaperPreview(examId, paperId),
    enabled: Boolean(examId && paperId),
    staleTime: Infinity,
    retry: false,
  });
}

export function useUploadQuestionPaper(examId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: { file: File; bookletCode?: string }) => uploadQuestionPaper(examId, input.file, input.bookletCode),
    onSuccess: data => {
      queryClient.setQueryData(previewKey(examId, data.paper.id), data);
      return queryClient.invalidateQueries({ queryKey: listKey(examId) });
    },
  });
}

export function useApproveQuestionPaper(examId: string, paperId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (questions: ApprovedQuestion[]) => approveQuestionPaper(examId, paperId, questions),
    onSuccess: () => Promise.all([
      queryClient.invalidateQueries({ queryKey: listKey(examId) }),
      queryClient.invalidateQueries({ queryKey: ['exams', examId, 'learning-outcomes'] }),
    ]),
  });
}

export function useDeleteQuestionPaper(examId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (paperId: string) => deleteQuestionPaper(examId, paperId),
    onSuccess: () => Promise.all([
      queryClient.invalidateQueries({ queryKey: listKey(examId) }),
      queryClient.invalidateQueries({ queryKey: ['exams', examId, 'learning-outcomes'] }),
    ]),
  });
}

export function useDownloadQuestionPaper(examId: string) {
  return useMutation({ mutationFn: (paperId: string) => downloadQuestionPaper(examId, paperId) });
}

export function useLoadQuestionPaperApproval(examId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (bookletCode?: string) => {
      const list = await queryClient.fetchQuery({ queryKey: listKey(examId), queryFn: () => getQuestionPapers(examId), staleTime: 0, retry: false });
      const booklets = list.booklets ?? [];
      if (!bookletCode || booklets.length === 0) return list.approval;
      return booklets.find(item => item.bookletCode === bookletCode)?.approval ?? null;
    },
  });
}

export function useAiParseQuestionPaper(examId: string, paperId: string) {
  return useMutation({ mutationFn: () => aiParseQuestionPaper(examId, paperId) });
}
