// Taslak sınavda yeniden yükleme ve dosya kaldırmada notlu öğrenci onayını doğrular.
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '../../services/apiError';
import * as examApi from '../../services/examApi';
import type { ImportPreview } from '../../types/api';
import { actionLabel } from '../admin/auditLabels';
import { NewExamPage } from './NewExamPage';

vi.mock('../../services/examApi', () => ({
  getImportPreview: vi.fn(),
  getExam: vi.fn(),
  uploadExamFiles: vi.fn(),
  uploadOpenEndedClassList: vi.fn(),
  removeImportFile: vi.fn(),
}));
vi.mock('../../services/opticalTemplateApi', () => ({ getOpticalTemplates: vi.fn().mockResolvedValue([]), bindExamTemplate: vi.fn() }));

const preview: ImportPreview = {
  importId: 'i1',
  opticalFileName: 'optik.txt',
  classListFileName: 'liste.xlsx',
  classListFileNames: ['liste.xlsx'],
  totalOpticalRecordCount: 2,
  validOpticalRecordCount: 2,
  invalidOpticalRecordCount: 0,
  studentCount: 2,
  opticalRecords: [],
  students: [],
  issues: [],
  warnings: [],
  createdAt: '2026-01-01T00:00:00Z',
};

const gradeRemoval = new ApiError('2 öğrencinin notu var', [], 409, { gradedStudentCount: 2, ungradedStudentCount: 1 });

function renderPage(search = '') {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[`/course/c1/exam/final/new?examId=e1${search}`]}>
        <Routes>
          <Route path="/course/:courseId/exam/:examType/new" element={<NewExamPage />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(examApi.getImportPreview).mockResolvedValue(preview);
});

describe('Yeniden yükleme onayı', () => {
  it('Y2_21_K40_ReuploadAsksBeforeRemovingGradedStudentsAndReportsUngraded', async () => {
    vi.mocked(examApi.uploadExamFiles)
      .mockRejectedValueOnce(gradeRemoval)
      .mockResolvedValue({ ...preview, removedGradedStudentCount: 2, removedUngradedStudentCount: 1 });
    const user = userEvent.setup();
    const { container } = renderPage();
    await user.click(await screen.findByRole('button', { name: 'Dosyaları Değiştir' }));
    const inputs = container.querySelectorAll<HTMLInputElement>('input[type="file"]');
    await user.upload(inputs[0], new File(['x'], 'yeni.txt', { type: 'text/plain' }));
    await user.upload(inputs[1], new File(['x'], 'yeni.xlsx'));
    await user.click(screen.getByRole('button', { name: 'Dosyaları Yükle' }));
    const dialog = within(await screen.findByRole('dialog'));
    expect(dialog.getByText(/2 öğrencinin notu var, silinsin mi\?/)).toBeInTheDocument();
    expect(examApi.removeImportFile).not.toHaveBeenCalled();
    await user.click(dialog.getByRole('button', { name: 'Notları Sil ve Yükle' }));
    await waitFor(() => expect(examApi.uploadExamFiles).toHaveBeenLastCalledWith('e1', expect.any(File), [expect.any(File)], true));
    expect(await screen.findByText('Yeni listede olmayan, notu bulunmayan 1 öğrenci silindi.')).toBeInTheDocument();
  });

  it('Y2_21_K40_FileRemovalRepeatsRequestOnlyAfterApproval', async () => {
    vi.mocked(examApi.removeImportFile).mockRejectedValueOnce(gradeRemoval).mockResolvedValue(undefined);
    const user = userEvent.setup();
    renderPage();
    await user.click(await screen.findByRole('button', { name: 'liste.xlsx kaldır' }));
    const dialog = within(await screen.findByRole('dialog'));
    expect(examApi.removeImportFile).toHaveBeenCalledTimes(1);
    await user.click(dialog.getByRole('button', { name: 'Notları Sil ve Kaldır' }));
    await waitFor(() => expect(examApi.removeImportFile).toHaveBeenLastCalledWith('e1', 'classList', 'liste.xlsx', true));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  });

  it('Y2_21_K40_OpenEndedClassListReuploadCanBeCancelled', async () => {
    vi.mocked(examApi.uploadOpenEndedClassList).mockRejectedValue(gradeRemoval);
    const user = userEvent.setup();
    renderPage('&mode=open-ended');
    await user.upload(await screen.findByLabelText('Sınıf listesi dosyası'), new File(['x'], 'yeni.xlsx'));
    await user.click(screen.getByRole('button', { name: 'Dosyaları Kaydet' }));
    const dialog = within(await screen.findByRole('dialog'));
    await user.click(dialog.getByRole('button', { name: 'Vazgeç' }));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(examApi.uploadOpenEndedClassList).toHaveBeenCalledTimes(1);
    expect(examApi.uploadOpenEndedClassList).toHaveBeenCalledWith('e1', [expect.any(File)], false);
  });

  it('Y2_21_K40_RemovalAuditActionHasTurkishLabel', () => {
    expect(actionLabel('GradedStudentsRemoved')).toBe('Notu olan öğrenciler listeden silindi');
  });
});
