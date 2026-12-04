// Önerilen optik şablona geçişi sırayla yürütür: optik dosyayı kaldırır, şablonu bağlar, aynı dosyaları yeniden yükler.
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { removeImportFile, uploadExamFiles } from '../services/examApi';
import { bindExamTemplate } from '../services/opticalTemplateApi';
import type { ImportPreview, OpticalTemplateSuggestion } from '../types/api';

export type TemplateSwitchStage = 'remove' | 'bind' | 'upload';

export interface TemplateSwitchInput {
  suggestion: OpticalTemplateSuggestion;
  opticalFile: File;
  classListFiles: File[];
  confirmGradeRemoval?: boolean;
}

export class TemplateSwitchError extends Error {
  constructor(readonly stage: TemplateSwitchStage, readonly reason: unknown) {
    super(reason instanceof Error ? reason.message : 'İşlem tamamlanamadı.');
    this.name = 'TemplateSwitchError';
  }
}

async function runStage<T>(stage: TemplateSwitchStage, action: () => Promise<T>): Promise<T> {
  try {
    return await action();
  } catch (error) {
    throw new TemplateSwitchError(stage, error);
  }
}

export function useSwitchOpticalTemplate(examId: string) {
  const queryClient = useQueryClient();
  return useMutation<ImportPreview, TemplateSwitchError, TemplateSwitchInput>({
    mutationFn: async ({ suggestion, opticalFile, classListFiles, confirmGradeRemoval }) => {
      await runStage('remove', () => removeImportFile(examId, 'optical'));
      await runStage('bind', () => bindExamTemplate(examId, suggestion.templateId));
      return runStage('upload', () => confirmGradeRemoval
        ? uploadExamFiles(examId, opticalFile, classListFiles, true)
        : uploadExamFiles(examId, opticalFile, classListFiles));
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: ['exams', examId] }),
  });
}
