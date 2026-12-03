/* Bologna içe aktarma ekranında fark, onay, hata, koordinatör hesabı ve toplu ders açma akışlarını doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '../../services/apiError';
import { authStore } from '../../services/authStore';
import * as bolognaApi from '../../services/bolognaApi';
import * as courseApi from '../../services/courseApi';
import * as organizationApi from '../../services/organizationApi';
import { DEPARTMENT_ID, FACULTY_ID, OTHER_DEPARTMENT_ID, head } from '../../test/authUsers';
import type { BolognaPreview, Organization } from '../../types/api';
import { BolognaPage } from './BolognaPage';

vi.mock('../../services/bolognaApi', () => ({
  previewFromBologna: vi.fn(),
  previewFromFile: vi.fn(),
  applyBolognaPreview: vi.fn(),
  downloadBolognaTemplate: vi.fn(),
  getMissingCoordinators: vi.fn(),
  createCoordinatorAccounts: vi.fn(),
}));
vi.mock('../../services/courseApi', () => ({ openTermCourses: vi.fn() }));
vi.mock('../../services/organizationApi', () => ({ getOrganization: vi.fn() }));

const organization: Organization = {
  faculties: [{
    id: FACULTY_ID,
    name: 'Teknoloji Fakültesi',
    deans: [],
    academicYears: [{
      id: 'y1',
      name: '2026-2027',
      isActive: true,
      terms: [
        { id: 't-acik', academicYearId: 'y1', academicYear: '2026-2027', season: 'Fall', status: 'Open' },
        { id: 't-kapali', academicYearId: 'y1', academicYear: '2026-2027', season: 'Spring', status: 'Closed' },
      ],
    }],
    departments: [
      { id: DEPARTMENT_ID, facultyId: FACULTY_ID, name: 'Bilgisayar Mühendisliği', heads: [] },
      { id: OTHER_DEPARTMENT_ID, facultyId: FACULTY_ID, name: 'Elektrik', heads: [] },
    ],
  }],
};

const preview: BolognaPreview = {
  previewId: 'p1',
  departmentId: DEPARTMENT_ID,
  source: 'Snapshot',
  retrievedAt: '2026-12-01T10:00:00Z',
  fallbackReason: 'Bologna sayfasına ulaşılamadı.',
  totalCourses: 3,
  unchangedCount: 1,
  warnings: [],
  missingCoordinators: [],
  courses: [
    {
      code: '3301101', name: 'Programlama I', kind: 'Changed', coordinatorChanged: false, warnings: [],
      fieldChanges: [{ field: 'type', oldValue: 'Elective', newValue: 'Compulsory' }],
      outcomeChanges: [{ kind: 'Changed', oldCode: 'D.Ö.Ç.1', oldDescription: 'Eski metin', newCode: 'D.Ö.Ç.1', newDescription: 'Yeni metin' }],
    },
    { code: '3301999', name: 'Eski Ders', kind: 'Removed', coordinatorChanged: false, warnings: [], fieldChanges: [], outcomeChanges: [] },
  ],
};

const coordinators = [
  { username: 'deniz.ornek@sds.local', displayName: 'Deniz Örnek', courseCodes: ['3301101'] },
  { username: 'ekin.kurgu@sds.local', displayName: 'Ekin Kurgu', courseCodes: ['3301202'] },
];

let client: QueryClient;

function renderPage() {
  client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  return render(<QueryClientProvider client={client}><MemoryRouter><BolognaPage /></MemoryRouter></QueryClientProvider>);
}

beforeEach(() => {
  vi.resetAllMocks();
  authStore.setSession('t', head());
  vi.mocked(organizationApi.getOrganization).mockResolvedValue(organization);
  vi.mocked(bolognaApi.getMissingCoordinators).mockResolvedValue([]);
});

describe('BolognaPage', () => {
  it('Y2_10_DepartmentHeadSeesOnlyOwnDepartment', async () => {
    renderPage();
    const select = await screen.findByLabelText('Bölüm');
    expect(within(select).getAllByRole('option').map(option => option.textContent)).toEqual(['Bilgisayar Mühendisliği']);
  });

  it('Y2_31_DiffShowsSourceDateAndOldNewValues', async () => {
    const user = userEvent.setup();
    vi.mocked(bolognaApi.previewFromBologna).mockResolvedValue(preview);
    renderPage();
    await user.click(await screen.findByRole('button', { name: /Bologna'dan Getir/ }));
    expect(await screen.findByText('Kayıtlı kopya')).toBeInTheDocument();
    expect(screen.getByText('Kopya tarihi')).toBeInTheDocument();
    expect(screen.getByText(/Bologna sayfasına ulaşılamadı/)).toBeInTheDocument();
    expect(screen.getByText('3301101 · Programlama I')).toBeInTheDocument();
    expect(screen.getByText('Eski Ders', { exact: false })).toBeInTheDocument();
    expect(screen.getByText('Seçmeli', { exact: false })).toBeInTheDocument();
    expect(screen.getByText(/Eski metin/)).toBeInTheDocument();
    expect(screen.getByText(/Yeni metin/)).toBeInTheDocument();
    expect(bolognaApi.applyBolognaPreview).not.toHaveBeenCalled();
  });

  it('Y2_31_ChangesAppliedOnlyAfterSelectionAndConfirmation', async () => {
    const user = userEvent.setup();
    vi.mocked(bolognaApi.previewFromBologna).mockResolvedValue(preview);
    vi.mocked(bolognaApi.applyBolognaPreview).mockResolvedValue({ newCourses: 0, updatedCourses: 1, deactivatedCourses: 0, newOutcomeVersions: 1 });
    renderPage();
    await user.click(await screen.findByRole('button', { name: /Bologna'dan Getir/ }));
    expect(await screen.findByRole('button', { name: 'Seçilenleri Uygula (0)' })).toBeDisabled();
    await user.click(screen.getByRole('checkbox', { name: '3301101 Programlama I seç' }));
    await user.click(screen.getByRole('button', { name: 'Seçilenleri Uygula (1)' }));
    expect(bolognaApi.applyBolognaPreview).not.toHaveBeenCalled();
    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Onayla ve Uygula' }));
    await waitFor(() => expect(bolognaApi.applyBolognaPreview).toHaveBeenCalledWith(DEPARTMENT_ID, { previewId: 'p1', courseCodes: ['3301101'] }));
    expect(await screen.findByText(/1 güncellenen ders/)).toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('Y2_31_StalePreviewConflictIsShownInConfirmation', async () => {
    const user = userEvent.setup();
    vi.mocked(bolognaApi.previewFromBologna).mockResolvedValue(preview);
    vi.mocked(bolognaApi.applyBolognaPreview).mockRejectedValue(new Error('Katalog önizlemeden sonra değişti; önizlemeyi yenileyin.'));
    renderPage();
    await user.click(await screen.findByRole('button', { name: /Bologna'dan Getir/ }));
    await user.click(await screen.findByRole('checkbox', { name: /Tümünü seç/ }));
    await user.click(screen.getByRole('button', { name: 'Seçilenleri Uygula (2)' }));
    await user.click(screen.getByRole('button', { name: 'Onayla ve Uygula' }));
    expect(await within(screen.getByRole('dialog')).findByText(/Katalog önizlemeden sonra değişti/)).toBeInTheDocument();
  });

  it('Y2_10_FileErrorsAreListedRowByRow', async () => {
    const user = userEvent.setup();
    vi.mocked(bolognaApi.previewFromFile).mockRejectedValue(new ApiError('Dosya okunamadı (2 hata).', ['Satır 3: ders kodu boş.', 'Satır 5: AKTS geçersiz.']));
    renderPage();
    const file = new File(['{}'], 'katalog.json', { type: 'application/json' });
    await user.upload(await screen.findByLabelText('Bologna dosyası'), file);
    expect(await screen.findByText('Satır 5: AKTS geçersiz.')).toBeInTheDocument();
    expect(bolognaApi.previewFromFile).toHaveBeenCalledWith(DEPARTMENT_ID, file);
  });

  it('Y2_10_WaitingIndicatorWarnsAboutLongFetch', async () => {
    const user = userEvent.setup();
    vi.mocked(bolognaApi.previewFromBologna).mockReturnValue(new Promise<BolognaPreview>(() => undefined));
    renderPage();
    await user.click(await screen.findByRole('button', { name: /Bologna'dan Getir/ }));
    expect(await screen.findByText(/2 dakikadan uzun sürebilir/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Bologna'dan Getir/ })).toBeDisabled();
  });

  it('Y2_10_EmptyDiffShowsEmptyState', async () => {
    const user = userEvent.setup();
    vi.mocked(bolognaApi.previewFromBologna).mockResolvedValue({ ...preview, source: 'Live', fallbackReason: null, courses: [], unchangedCount: 3 });
    renderPage();
    await user.click(await screen.findByRole('button', { name: /Bologna'dan Getir/ }));
    expect(await screen.findByText('Fark bulunmuyor')).toBeInTheDocument();
  });

  it('Y2_11_AccountCreationIsOffByDefault', async () => {
    vi.mocked(bolognaApi.getMissingCoordinators).mockResolvedValue(coordinators);
    renderPage();
    expect(await screen.findByRole('checkbox', { name: 'Öğretim elemanı hesabı oluştur' })).not.toBeChecked();
    expect(screen.queryByRole('button', { name: /Hesapları Oluştur/ })).not.toBeInTheDocument();
  });

  it('Y2_11_TemporaryPasswordsAreShownOnceAndNotCached', async () => {
    const user = userEvent.setup();
    vi.mocked(bolognaApi.getMissingCoordinators).mockResolvedValue(coordinators);
    vi.mocked(bolognaApi.createCoordinatorAccounts).mockResolvedValue({
      passwordDelivery: 'Response',
      created: [{ userId: 'u9', username: 'deniz.ornek@sds.local', displayName: 'Deniz Örnek', temporaryPassword: 'Gecici-Deger-1' }],
      linkedExisting: [],
      linkedCourseCount: 1,
    });
    renderPage();
    await user.click(await screen.findByRole('checkbox', { name: 'Öğretim elemanı hesabı oluştur' }));
    await user.click(screen.getByRole('checkbox', { name: 'Ekin Kurgu seç' }));
    await user.click(screen.getByRole('button', { name: 'Hesapları Oluştur (1)' }));
    expect(await screen.findByText('Gecici-Deger-1')).toBeInTheDocument();
    expect(bolognaApi.createCoordinatorAccounts).toHaveBeenCalledWith(DEPARTMENT_ID, ['deniz.ornek@sds.local']);
    await waitFor(() => {
      const cached = JSON.stringify([
        client.getMutationCache().getAll().map(mutation => mutation.state.data ?? null),
        client.getQueryCache().getAll().map(query => query.state.data ?? null),
      ]);
      expect(cached).not.toContain('Gecici-Deger-1');
    });
    await user.click(screen.getByRole('button', { name: 'Şifreleri Kapat' }));
    expect(screen.queryByText('Gecici-Deger-1')).not.toBeInTheDocument();
  });

  it('Y2_11_FileDeliveryExplainsWherePasswordsAre', async () => {
    const user = userEvent.setup();
    vi.mocked(bolognaApi.getMissingCoordinators).mockResolvedValue(coordinators);
    vi.mocked(bolognaApi.createCoordinatorAccounts).mockResolvedValue({
      passwordDelivery: 'File',
      created: [{ userId: 'u9', username: 'deniz.ornek@sds.local', displayName: 'Deniz Örnek', temporaryPassword: null }],
      linkedExisting: [],
      linkedCourseCount: 1,
    });
    renderPage();
    await user.click(await screen.findByRole('checkbox', { name: 'Öğretim elemanı hesabı oluştur' }));
    await user.click(screen.getByRole('button', { name: 'Hesapları Oluştur (2)' }));
    expect(await screen.findByText(/geliştirme şifre dosyasına yazıldı/)).toBeInTheDocument();
  });

  it('K21_BulkOpenWarnsAboutMissingAccountsAndReportsResult', async () => {
    const user = userEvent.setup();
    vi.mocked(bolognaApi.getMissingCoordinators).mockResolvedValue(coordinators);
    vi.mocked(courseApi.openTermCourses).mockResolvedValue({
      candidateCount: 5,
      openedCount: 4,
      skippedCount: 1,
      withoutResponsible: [{ courseId: 'c1', code: '3301202', name: 'Veri Yapıları', coordinatorName: 'Ekin Kurgu' }],
    });
    renderPage();
    await screen.findByText('2 koordinatörün hesabı yok.');
    const term = screen.getByLabelText('Dönem');
    expect(within(term).getAllByRole('option').map(option => option.textContent)).toEqual(['2026-2027 Güz']);
    await user.click(screen.getByRole('button', { name: 'Dönemin Derslerini Aç' }));
    expect(within(screen.getByRole('dialog')).getByText(/Önce hesapları oluşturun/)).toBeInTheDocument();
    expect(courseApi.openTermCourses).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: 'Onayla ve Aç' }));
    expect(await screen.findByText(/4 ders açıldı/)).toBeInTheDocument();
    expect(screen.getByText('3301202 · Veri Yapıları (Ekin Kurgu)')).toBeInTheDocument();
    expect(vi.mocked(courseApi.openTermCourses).mock.calls[0]?.[0]).toEqual({ departmentId: DEPARTMENT_ID, termId: 't-acik' });
  });
});
