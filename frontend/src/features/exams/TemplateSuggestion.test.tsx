// Uyan optik şablon önerisinin yalnız onayla uygulanmasını, adım hatalarını ve notlu öğrenci onayıyla birlikte çalışmasını doğrular.
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '../../services/apiError';
import * as examApi from '../../services/examApi';
import * as templateApi from '../../services/opticalTemplateApi';
import * as paperApi from '../../services/questionPaperApi';
import type { Exam, ImportPreview } from '../../types/api';
import { NewExamPage } from './NewExamPage';

vi.mock('../../services/examApi', () => ({ getExam: vi.fn(), getImportPreview: vi.fn(), uploadExamFiles: vi.fn(), removeImportFile: vi.fn() }));
vi.mock('../../services/questionPaperApi', () => ({ getQuestionPapers: vi.fn() }));
vi.mock('../../services/opticalTemplateApi', () => ({ getOpticalTemplates: vi.fn(), bindExamTemplate: vi.fn() }));

const base: ImportPreview = {
  importId: 'i1',
  opticalFileName: 'optik.txt',
  classListFileName: 'liste.xlsx',
  classListFileNames: ['liste.xlsx'],
  totalOpticalRecordCount: 17,
  validOpticalRecordCount: 0,
  invalidOpticalRecordCount: 17,
  studentCount: 17,
  opticalRecords: [],
  students: [],
  issues: [],
  warnings: [],
  createdAt: '2026-01-01T00:00:00Z',
};
const message = 'Örnek Form şablonuyla 17/17 geçerli, geçilsin mi?';
const suggested: ImportPreview = {
  ...base,
  templateSuggestion: { templateId: 't2', templateName: 'Örnek Form', versionNo: 1, validRecordCount: 17, totalRecordCount: 17, matchedStudentCount: 17, message },
};
const fixed: ImportPreview = { ...base, validOpticalRecordCount: 17, invalidOpticalRecordCount: 0 };
const optical = new File(['x'], 'optik.txt', { type: 'text/plain' });
const classList = new File(['x'], 'liste.xlsx');

async function uploadFiles(evaluationType: Exam['evaluationType'] = 'MultipleChoice') {
  vi.mocked(examApi.getExam).mockResolvedValue({ id: 'e1', courseId: 'c1', evaluationType, status: 'Draft', opticalTemplateId: 't1' } as Exam);
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  const view = render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={['/course/c1/exam/final/new?examId=e1']}>
        <Routes>
          <Route path="/course/:courseId/exam/:examType/new" element={<NewExamPage />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
  const user = userEvent.setup();
  await screen.findByRole('button', { name: 'Dosyaları Yükle' });
  const inputs = view.container.querySelectorAll<HTMLInputElement>('input[type="file"]');
  await user.upload(inputs[0], optical);
  await user.upload(inputs[1], classList);
  await user.click(screen.getByRole('button', { name: 'Dosyaları Yükle' }));
  return user;
}

function order(mock: { mock: { invocationCallOrder: number[] } }, index = 0) {
  return mock.mock.invocationCallOrder[index];
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(paperApi.getQuestionPapers).mockResolvedValue({ papers: [], approval: null, booklets: [] });
  vi.mocked(templateApi.getOpticalTemplates).mockResolvedValue([]);
  vi.mocked(templateApi.bindExamTemplate).mockResolvedValue({} as Exam);
  vi.mocked(examApi.getImportPreview).mockRejectedValue(new Error('yok'));
  vi.mocked(examApi.removeImportFile).mockResolvedValue(undefined);
  vi.mocked(examApi.uploadExamFiles).mockResolvedValueOnce(suggested).mockResolvedValue(fixed);
});

describe('Optik şablon önerisi', () => {
  it.each(['MultipleChoice', 'Mixed'] as const)('KK4_K11_ApprovalRemovesBindsAndReuploadsSameFiles_%s', async evaluationType => {
    const user = await uploadFiles(evaluationType);
    const dialog = within(await screen.findByRole('dialog'));
    expect(dialog.getByText(new RegExp('17/17 geçerli, geçilsin mi'))).toBeInTheDocument();
    expect(examApi.removeImportFile).not.toHaveBeenCalled();
    await user.click(dialog.getByRole('button', { name: 'Şablonu Değiştir ve Yükle' }));
    await waitFor(() => expect(examApi.uploadExamFiles).toHaveBeenCalledTimes(2));
    expect(examApi.removeImportFile).toHaveBeenCalledWith('e1', 'optical');
    expect(templateApi.bindExamTemplate).toHaveBeenCalledWith('e1', 't2');
    expect(order(vi.mocked(examApi.removeImportFile))).toBeLessThan(order(vi.mocked(templateApi.bindExamTemplate)));
    expect(order(vi.mocked(templateApi.bindExamTemplate))).toBeLessThan(order(vi.mocked(examApi.uploadExamFiles), 1));
    const second = vi.mocked(examApi.uploadExamFiles).mock.calls[1];
    expect(second[1]).toBe(optical);
    expect(second[2][0]).toBe(classList);
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  });

  it('KK4_K11_RejectionChangesNothing', async () => {
    const user = await uploadFiles();
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Vazgeç' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(examApi.removeImportFile).not.toHaveBeenCalled();
    expect(templateApi.bindExamTemplate).not.toHaveBeenCalled();
    expect(examApi.uploadExamFiles).toHaveBeenCalledTimes(1);
  });

  it.each([
    ['remove', /Şablon değiştirilmedi/],
    ['bind', /şablon değiştirilemedi\. Sınav eski şablona bağlı/],
    ['upload', /dosyalar yeniden yüklenemedi/],
  ] as const)('KK4_K11_FailedStepExplainsState_%s', async (stage, expected) => {
    const failure = new Error('Sunucu hatası.');
    if (stage === 'remove') vi.mocked(examApi.removeImportFile).mockRejectedValue(failure);
    if (stage === 'bind') vi.mocked(templateApi.bindExamTemplate).mockRejectedValue(failure);
    if (stage === 'upload') vi.mocked(examApi.uploadExamFiles).mockReset().mockResolvedValueOnce(suggested).mockRejectedValue(failure);
    const user = await uploadFiles();
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Şablonu Değiştir ve Yükle' }));
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent(expected);
    expect(alert).toHaveTextContent('Sunucu hatası.');
    if (stage === 'remove') expect(templateApi.bindExamTemplate).not.toHaveBeenCalled();
    if (stage === 'bind') expect(examApi.uploadExamFiles).toHaveBeenCalledTimes(1);
  });

  it('KK4_K40_SuggestionFollowsGradeRemovalConfirmation', async () => {
    vi.mocked(examApi.uploadExamFiles)
      .mockReset()
      .mockRejectedValueOnce(new ApiError('notlu', [], 409, { gradedStudentCount: 2 }))
      .mockResolvedValueOnce(suggested)
      .mockResolvedValue(fixed);
    const user = await uploadFiles();
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Notları Sil ve Yükle' }));
    await user.click(await screen.findByRole('button', { name: 'Şablonu Değiştir ve Yükle' }));
    await waitFor(() => expect(examApi.uploadExamFiles).toHaveBeenCalledTimes(3));
    expect(vi.mocked(examApi.uploadExamFiles).mock.calls[2]).toHaveLength(3);
  });

  it('KK4_K40_DecliningRemovalAfterSwitchKeepsStateMessage', async () => {
    vi.mocked(examApi.uploadExamFiles)
      .mockReset()
      .mockResolvedValueOnce(suggested)
      .mockRejectedValue(new ApiError('notlu', [], 409, { gradedStudentCount: 1 }));
    const user = await uploadFiles();
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Şablonu Değiştir ve Yükle' }));
    const dialog = within(await screen.findByRole('dialog', { name: 'Notlu öğrenciler silinecek' }));
    await user.click(dialog.getByRole('button', { name: 'Vazgeç' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(screen.getByRole('alert')).toHaveTextContent(/dosyalar yeniden yüklenemedi/);
    expect(examApi.uploadExamFiles).toHaveBeenCalledTimes(2);
  });

  it('KK4_K40_ReuploadAfterSwitchAsksBeforeRemovingGrades', async () => {
    vi.mocked(examApi.uploadExamFiles)
      .mockReset()
      .mockResolvedValueOnce(suggested)
      .mockRejectedValueOnce(new ApiError('notlu', [], 409, { gradedStudentCount: 1 }))
      .mockResolvedValue(fixed);
    const user = await uploadFiles();
    await user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Şablonu Değiştir ve Yükle' }));
    const dialog = within(await screen.findByRole('dialog', { name: 'Notlu öğrenciler silinecek' }));
    await user.click(dialog.getByRole('button', { name: 'Notları Sil ve Yükle' }));
    await waitFor(() => expect(examApi.uploadExamFiles).toHaveBeenLastCalledWith('e1', optical, [classList], true));
  });
});
