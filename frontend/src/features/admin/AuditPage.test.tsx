/* Denetim Kaydı sekmesinin liste, filtre, boş/hata durumları ve geri alma penceresini doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as auditApi from '../../services/auditApi';
import { authStore } from '../../services/authStore';
import { dean, head, instructor } from '../../test/authUsers';
import type { AuditEntry, AuditEntryPage } from '../../types/api';
import { downloadBlob } from '../exams/downloadBlob';
import { AdminPage } from './AdminPage';
import { AuditPage } from './AuditPage';

vi.mock('../../services/auditApi', () => ({ getAuditEntries: vi.fn(), undoAuditEntry: vi.fn(), exportAuditEntries: vi.fn() }));
vi.mock('../exams/downloadBlob', () => ({ downloadBlob: vi.fn() }));

const getEntries = vi.mocked(auditApi.getAuditEntries);
const undoEntry = vi.mocked(auditApi.undoAuditEntry);
const exportEntries = vi.mocked(auditApi.exportAuditEntries);
const saveFile = vi.mocked(downloadBlob);

function entry(overrides: Partial<AuditEntry> = {}): AuditEntry {
  return {
    id: 'a1',
    createdAt: '2026-11-30T10:00:00Z',
    actorUserId: 'u1',
    actorName: 'Ali Hoca',
    action: 'GradeAdjusted',
    targetType: 'GradeAdjustment',
    targetId: 't1',
    courseId: 'c1',
    courseCode: 'BM101',
    courseName: 'Programlama',
    oldValue: '50',
    newValue: '60',
    reason: 'Kağıt yeniden okundu',
    reversesEntryId: null,
    reversedByEntryId: null,
    canUndo: true,
    ...overrides,
  };
}

function page(items: AuditEntry[], totalCount = items.length): AuditEntryPage {
  return { items, page: 1, pageSize: 25, totalCount };
}

function renderAudit() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  return render(<QueryClientProvider client={client}><AuditPage /></QueryClientProvider>);
}

beforeEach(() => {
  vi.resetAllMocks();
});

describe('AuditPage', () => {
  it('T2_Y2_9_AuditTableShowsTurkishActionLabelAndRawUnknownAction', async () => {
    getEntries.mockResolvedValue(page([entry(), entry({ id: 'a2', action: 'FutureAction', canUndo: false })]));
    renderAudit();
    const table = within(await screen.findByRole('table'));
    expect(table.getByText('Not düzeltildi')).toBeInTheDocument();
    expect(screen.getByText('FutureAction')).toBeInTheDocument();
    expect(screen.getAllByText('BM101 · Programlama').length).toBe(2);
    expect(screen.getAllByRole('button', { name: 'Geri Al' })).toHaveLength(1);
  });

  it('T2_Y6_16_BonusEntryHasTurkishLabelsAndCanBeUndone', async () => {
    getEntries.mockResolvedValue(page([
      entry({ action: 'BonusApplied', targetType: 'GradeBonus', oldValue: null, newValue: 'Amount=5;Students=2' }),
      entry({ id: 'a2', action: 'GradeBonusUndone', targetType: 'GradeBonus', canUndo: false }),
    ]));
    renderAudit();
    const table = within(await screen.findByRole('table'));
    expect(table.getByText('Bonus uygulandı')).toBeInTheDocument();
    expect(table.getByText('Bonus geri alındı')).toBeInTheDocument();
    expect(table.getAllByText('Bonus işlemi')).toHaveLength(2);
    expect(table.getAllByRole('button', { name: 'Geri Al' })).toHaveLength(1);
  });

  it('T2_Y2_9_AuditShowsEmptyAndErrorWithRetry', async () => {
    getEntries.mockResolvedValueOnce(page([]));
    const view = renderAudit();
    expect(await screen.findByText('Denetim kaydı bulunamadı.')).toBeInTheDocument();
    view.unmount();
    getEntries.mockRejectedValueOnce(new Error('Sunucu hatası.'));
    getEntries.mockResolvedValueOnce(page([entry()]));
    renderAudit();
    expect(await screen.findByText('Sunucu hatası.')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Tekrar Dene' }));
    expect(within(await screen.findByRole('table')).getByText('Not düzeltildi')).toBeInTheDocument();
  });

  it('T2_Y2_9_AuditFiltersAndPagingAreSentToApi', async () => {
    getEntries.mockResolvedValue(page([entry()], 60));
    const user = userEvent.setup();
    renderAudit();
    await screen.findByRole('table');
    await user.selectOptions(screen.getByLabelText('İşlem'), 'GradeAdjusted');
    await user.selectOptions(screen.getByLabelText('Hedef türü'), 'GradeAdjustment');
    await waitFor(() => expect(getEntries).toHaveBeenLastCalledWith(expect.objectContaining({ page: 1, action: 'GradeAdjusted', targetType: 'GradeAdjustment' })));
    await user.click(screen.getByRole('button', { name: 'Sonraki' }));
    await waitFor(() => expect(getEntries).toHaveBeenLastCalledWith(expect.objectContaining({ page: 2, action: 'GradeAdjusted' })));
  });

  it('R_AuditPdf_5_PdfButtonSendsCurrentFiltersWithoutPagingAndSavesFile', async () => {
    getEntries.mockResolvedValue(page([entry()], 60));
    const blob = new Blob(['pdf']);
    exportEntries.mockResolvedValue({ blob, fileName: 'islem-kayitlari-20261209.pdf' });
    const user = userEvent.setup();
    renderAudit();
    await screen.findByRole('table');
    await user.selectOptions(screen.getByLabelText('İşlem'), 'GradeAdjusted');
    await user.click(screen.getByRole('button', { name: 'Sonraki' }));
    await user.click(screen.getByRole('button', { name: 'PDF İndir' }));
    await waitFor(() => expect(exportEntries).toHaveBeenCalledTimes(1));
    const sent = exportEntries.mock.calls[0][0];
    expect(sent).toEqual(expect.objectContaining({ action: 'GradeAdjusted' }));
    expect(sent).not.toHaveProperty('page');
    expect(sent).not.toHaveProperty('pageSize');
    await waitFor(() => expect(saveFile).toHaveBeenCalledWith(blob, 'islem-kayitlari-20261209.pdf'));
  });

  it('R_AuditPdf_5_PdfButtonIsVisibleAndShowsServerErrorOnFailure', async () => {
    getEntries.mockResolvedValue(page([]));
    exportEntries.mockRejectedValue(new Error('Denetim kaydını görüntüleme yetkiniz yok.'));
    const user = userEvent.setup();
    renderAudit();
    await user.click(await screen.findByRole('button', { name: 'PDF İndir' }));
    expect(await screen.findByText('Denetim kaydını görüntüleme yetkiniz yok.')).toBeInTheDocument();
    expect(saveFile).not.toHaveBeenCalled();
  });

  it('T2_Y6_16_UndoRequiresReasonShowsServerErrorAndInvalidatesList', async () => {
    getEntries.mockResolvedValue(page([entry()]));
    undoEntry.mockRejectedValueOnce(new Error('Bu işlem daha önce geri alınmış.'));
    undoEntry.mockResolvedValueOnce(entry({ id: 'a3' }));
    const user = userEvent.setup();
    renderAudit();
    await user.click(await screen.findByRole('button', { name: 'Geri Al' }));
    const dialog = within(screen.getByRole('dialog', { name: 'İşlemi Geri Al' }));
    await user.click(dialog.getByRole('button', { name: 'Geri Al' }));
    expect(await screen.findByText('Geri alma için gerekçe girilmelidir.')).toBeInTheDocument();
    expect(undoEntry).not.toHaveBeenCalled();
    await user.type(screen.getByLabelText('Geri alma gerekçesi'), 'Hatalı düzeltme');
    await user.click(dialog.getByRole('button', { name: 'Geri Al' }));
    expect(await screen.findByText('Bu işlem daha önce geri alınmış.')).toBeInTheDocument();
    const callsBefore = getEntries.mock.calls.length;
    await user.click(dialog.getByRole('button', { name: 'Geri Al' }));
    await waitFor(() => expect(undoEntry).toHaveBeenLastCalledWith('a1', 'Hatalı düzeltme'));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    await waitFor(() => expect(getEntries.mock.calls.length).toBeGreaterThan(callsBefore));
  });
});

describe('AdminPage audit tab', () => {
  function renderAdmin() {
    getEntries.mockResolvedValue(page([]));
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    return render(
      <QueryClientProvider client={client}>
        <MemoryRouter initialEntries={['/yonetim?sekme=denetim']}><AdminPage /></MemoryRouter>
      </QueryClientProvider>,
    );
  }

  it('T2_Y2_9_AuditTabVisibleToDeanAndDepartmentHeadOnly', async () => {
    authStore.setSession('token', dean());
    const deanView = renderAdmin();
    expect(await screen.findByRole('tab', { name: 'Denetim Kaydı' })).toHaveAttribute('aria-selected', 'true');
    deanView.unmount();
    authStore.setSession('token', head());
    const headView = renderAdmin();
    expect(await screen.findByRole('tab', { name: 'Denetim Kaydı' })).toBeInTheDocument();
    headView.unmount();
    authStore.setSession('token', instructor());
    renderAdmin();
    expect(screen.queryByRole('tab', { name: 'Denetim Kaydı' })).not.toBeInTheDocument();
  });
});
