/* Optik Form Ayarları sekmesinde hata, yeni form ve varsayılan yapma davranışlarını doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as api from '../../services/opticalTemplateApi';
import type { OpticalTemplate } from '../../types/api';
import { OpticalFormPanel } from './OpticalFormPanel';

vi.mock('../../services/opticalTemplateApi', () => ({
  getOpticalTemplates: vi.fn(),
  bindExamTemplate: vi.fn(),
  createOpticalTemplate: vi.fn(),
  updateOpticalTemplate: vi.fn(),
  setDefaultOpticalTemplate: vi.fn(),
  clearDefaultOpticalTemplate: vi.fn(),
  copyOpticalTemplate: vi.fn(),
  getOpticalTemplateVersions: vi.fn(),
}));

const getTemplates = vi.mocked(api.getOpticalTemplates);
const createTemplate = vi.mocked(api.createOpticalTemplate);
const updateTemplate = vi.mocked(api.updateOpticalTemplate);
const setDefault = vi.mocked(api.setDefaultOpticalTemplate);

function template(id: string, name: string, isDefault: boolean, answersStart: number, answersLength: number): OpticalTemplate {
  return {
    id,
    name,
    isDefault,
    versionCount: 1,
    createdAt: '2026-01-01T00:00:00Z',
    facultyId: 'f1',
    facultyName: 'Teknoloji Fakültesi',
    isSystem: false,
    currentVersion: {
      id: `${id}-v1`,
      versionNo: 1,
      studentNumberStart: 0,
      studentNumberLength: 9,
      studentNameStart: 10,
      studentNameLength: 30,
      bookletTypeStart: 40,
      bookletTypeLength: 1,
      examTypeStart: 9,
      examTypeLength: 1,
      answersStart,
      answersLength,
      blankMarkChar: ' ',
      doubleMarkChar: '*',
      encodingMode: 'Auto',
      createdAt: '2026-01-01T00:00:00Z',
      createdByUserId: null,
      createdByName: '',
    },
  };
}

function renderPanel() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <OpticalFormPanel />
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  getTemplates.mockResolvedValue([
    template('t1', 'Selçuk Standart Optik Form', true, 41, 30),
    template('t2', 'Örnek dosya düzeni', false, 41, 30),
  ]);
  vi.mocked(api.getOpticalTemplateVersions).mockResolvedValue([]);
});

describe('OpticalFormPanel', () => {
  it('R_FOTO_3_ListsTemplatesWithActiveBadge', async () => {
    renderPanel();
    expect(await screen.findByRole('button', { name: /Selçuk Standart Optik Form/ })).toHaveTextContent('aktif');
    expect(screen.getByRole('button', { name: /Örnek dosya düzeni/ })).not.toHaveTextContent('aktif');
    expect(screen.getByText(/71 karakter, 30 cevap/)).toBeInTheDocument();
  });

  it('R_FOTO_8_OverlappingFieldsBlockSaveWithTurkishError', async () => {
    const user = userEvent.setup();
    renderPanel();
    await screen.findByRole('button', { name: /Selçuk Standart Optik Form/ });
    const ends = screen.getAllByLabelText('Bitiş');
    await user.clear(ends[2]);
    await user.type(ends[2], '41');
    expect(await screen.findByText('Ad Soyad ile Kitapçık alanları çakışıyor.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Kaydet' })).toBeDisabled();
  });

  it('R_FOTO_4_NewFormRequiresNameAndPostsOneBasedFieldsAsOffsets', async () => {
    const user = userEvent.setup();
    createTemplate.mockResolvedValue(template('t3', 'Yeni Form', false, 42, 25));
    renderPanel();
    await screen.findByRole('button', { name: /Selçuk Standart Optik Form/ });
    await user.click(screen.getByRole('button', { name: /Yeni form düzeni/ }));
    expect(screen.getByRole('button', { name: 'Kaydet' })).toBeDisabled();
    expect(screen.getByText('Form adı zorunludur.')).toBeInTheDocument();
    await user.type(screen.getByLabelText('Form adı'), 'Yeni Form');
    const starts = screen.getAllByLabelText('Başlangıç');
    const ends = screen.getAllByLabelText('Bitiş');
    await user.clear(starts[4]);
    await user.type(starts[4], '43');
    await user.clear(ends[4]);
    await user.type(ends[4], '67');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(createTemplate).toHaveBeenCalledTimes(1));
    const sent = createTemplate.mock.calls[0][0];
    expect(sent.name).toBe('Yeni Form');
    expect(sent.answersStart).toBe(42);
    expect(sent.answersLength).toBe(25);
    expect(sent.blankMarkChar).toBe(' ');
    expect(sent.doubleMarkChar).toBe('*');
  });

  it('R_FOTO_6_SetDefaultCallsDefaultEndpoint', async () => {
    const user = userEvent.setup();
    setDefault.mockResolvedValue(template('t2', 'Örnek dosya düzeni', true, 41, 30));
    renderPanel();
    await user.click(await screen.findByRole('button', { name: /Örnek dosya düzeni/ }));
    await user.click(await screen.findByRole('button', { name: 'Varsayılan yap' }));
    await waitFor(() => expect(setDefault).toHaveBeenCalledTimes(1));
    expect(setDefault.mock.calls[0][0]).toBe('t2');
  });

  it('Y6_10_EditingShowsNewVersionNoticeAndSavesViaUpdate', async () => {
    const user = userEvent.setup();
    updateTemplate.mockResolvedValue(template('t1', 'Selçuk Standart Optik Form', true, 41, 30));
    renderPanel();
    await screen.findByRole('button', { name: /Selçuk Standart Optik Form/ });
    expect(screen.getByText('Bu değişiklik yeni sürüm olarak kaydedilir; mevcut sınavlar eski sürümle kalır.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(updateTemplate).toHaveBeenCalledTimes(1));
    expect(updateTemplate.mock.calls[0][0]).toBe('t1');
    expect(updateTemplate.mock.calls[0][1].isDefault).toBe(true);
  });

  it('R_FOTO_8_ShortPastedLineDoesNotCrash', async () => {
    const user = userEvent.setup();
    renderPanel();
    await screen.findByRole('button', { name: /Selçuk Standart Optik Form/ });
    const input = screen.getByLabelText('Optik okuyucudan bir satır yapıştır');
    await user.clear(input);
    await user.type(input, '211100011F');
    expect(screen.getByLabelText('Öğrenci No okunan değer')).toHaveTextContent('211100011');
    expect(screen.getByRole('button', { name: 'Kaydet' })).toBeEnabled();
  });

  it('T2_Y6_11_SystemTemplateIsReadOnlyAndCanBeCopied', async () => {
    const user = userEvent.setup();
    const system = { ...template('s1', 'Sistem Formu', true, 41, 30), facultyId: null, facultyName: '', isSystem: true };
    getTemplates.mockResolvedValue([system]);
    vi.mocked(api.copyOpticalTemplate).mockResolvedValue(template('t9', 'Fakülte Kopyası', false, 41, 30));
    renderPanel();
    await screen.findByRole('button', { name: /Sistem Formu/ });
    expect(screen.queryByRole('button', { name: 'Kaydet' })).not.toBeInTheDocument();
    expect(screen.getByLabelText('Form adı')).toBeDisabled();
    expect(screen.getAllByLabelText('Başlangıç')[0]).toBeDisabled();
    expect(screen.getByText(/Sistem varsayılanı şablonlar değiştirilemez/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Kopyala' }));
    await user.type(screen.getByLabelText('Kopya adı (isteğe bağlı)'), 'Fakülte Kopyası');
    await user.click(screen.getByRole('button', { name: 'Kopyayı Oluştur' }));
    await waitFor(() => expect(api.copyOpticalTemplate).toHaveBeenCalledWith('s1', { name: 'Fakülte Kopyası', facultyId: undefined }));
  });

  it('K36_SystemTemplateHidesSetDefaultButton', async () => {
    getTemplates.mockResolvedValue([{ ...template('s1', 'Sistem Formu', false, 41, 30), facultyId: null, facultyName: '', isSystem: true }]);
    renderPanel();
    await screen.findByRole('button', { name: /Sistem Formu/ });
    expect(screen.getByRole('button', { name: 'Kopyala' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Varsayılan yap' })).not.toBeInTheDocument();
  });

  it('K36_OwnDefaultCanReturnToSystemDefault', async () => {
    const user = userEvent.setup();
    vi.mocked(api.clearDefaultOpticalTemplate).mockResolvedValue(template('t1', 'Selçuk Standart Optik Form', false, 41, 30));
    renderPanel();
    await user.click(await screen.findByRole('button', { name: 'Sistem varsayılanına dön' }));
    await waitFor(() => expect(api.clearDefaultOpticalTemplate).toHaveBeenCalledTimes(1));
    expect(vi.mocked(api.clearDefaultOpticalTemplate).mock.calls[0][0]).toBe('t1');
    await user.click(screen.getByRole('button', { name: /Örnek dosya düzeni/ }));
    expect(screen.queryByRole('button', { name: 'Sistem varsayılanına dön' })).not.toBeInTheDocument();
  });

  it('K36_SystemDefaultHidesReturnButton', async () => {
    getTemplates.mockResolvedValue([{ ...template('s1', 'Sistem Formu', true, 41, 30), facultyId: null, facultyName: '', isSystem: true }]);
    renderPanel();
    await screen.findByRole('button', { name: /Sistem Formu/ });
    expect(screen.queryByRole('button', { name: 'Sistem varsayılanına dön' })).not.toBeInTheDocument();
  });

  it('T2_Y6_11_ShowsTemplateVersionHistory', async () => {
    const current = template('t1', 'Selçuk Standart Optik Form', true, 41, 30).currentVersion;
    vi.mocked(api.getOpticalTemplateVersions).mockResolvedValue([{ ...current, createdByName: 'Dekan Kullanıcı' }]);
    renderPanel();
    const table = within(await screen.findByRole('table'));
    expect(table.getByText('Dekan Kullanıcı')).toBeInTheDocument();
    expect(table.getByText('Güncel')).toBeInTheDocument();
    expect(table.getByText('42–71')).toBeInTheDocument();
    expect(api.getOpticalTemplateVersions).toHaveBeenCalledWith('t1');
  });
});
