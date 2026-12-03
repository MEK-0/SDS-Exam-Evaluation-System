/* Notlandırma sekmesinde doğrulamayı, zorunlu gerekçeyi, yürürlük dönemi seçimini ve sürüm geçmişini sınar. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as adminApi from '../../services/adminApi';
import * as organizationApi from '../../services/organizationApi';
import { authStore } from '../../services/authStore';
import { dean } from '../../test/authUsers';
import type { GradingPolicy, Organization } from '../../types/api';
import { GradingPanel } from './GradingPanel';

vi.mock('../../services/adminApi', () => ({ getGradingPolicy: vi.fn(), getGradingPolicyVersions: vi.fn(), updateGradingPolicy: vi.fn() }));
vi.mock('../../services/organizationApi', () => ({ getOrganization: vi.fn() }));

const getPolicy = vi.mocked(adminApi.getGradingPolicy);
const updatePolicy = vi.mocked(adminApi.updateGradingPolicy);

const policy: GradingPolicy = {
  id: 'p1',
  aaMinimum: 88,
  baMinimum: 80,
  bbMinimum: 73,
  cbMinimum: 66,
  ccMinimum: 60,
  dcMinimum: 50,
  midtermWeight: 40,
  finalWeight: 60,
  makeUpWeight: 60,
  updatedAt: '2026-01-01T00:00:00Z',
  facultyId: 'f1',
  facultyName: 'Teknoloji Fakültesi',
  versionNo: 1,
  effectiveTermId: 'term-fall',
  effectiveTermName: '2026-2027 Güz',
  makeUpPolicy: 'ReplacesFinal',
  reason: 'İlk kural',
  createdByName: 'Dekan Kullanıcı',
};

const organization: Organization = {
  faculties: [{
    id: 'f1',
    name: 'Teknoloji Fakültesi',
    deans: [],
    departments: [],
    academicYears: [{
      id: 'y1',
      name: '2026-2027',
      isActive: true,
      terms: [
        { id: 'term-fall', academicYearId: 'y1', academicYear: '2026-2027', season: 'Fall', status: 'Archived' },
        { id: 'term-spring', academicYearId: 'y1', academicYear: '2026-2027', season: 'Spring', status: 'Open' },
      ],
    }],
  }],
};

function renderPanel() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <GradingPanel />
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  getPolicy.mockResolvedValue(policy);
  vi.mocked(adminApi.getGradingPolicyVersions).mockResolvedValue([policy]);
  vi.mocked(organizationApi.getOrganization).mockResolvedValue(organization);
});

describe('GradingPanel', () => {
  it('R21_1_ValidPolicyShowsTotal100AndEnablesSave', async () => {
    renderPanel();
    expect(await screen.findByText(/Vize \+ Final Toplamı: 100%/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Kaydet' })).toBeEnabled();
  });

  it('R21_1_NonDescendingThresholdsDisableSaveWithWarning', async () => {
    const user = userEvent.setup();
    renderPanel();
    const input = await screen.findByLabelText('BB alt sınırı');
    await user.clear(input);
    await user.type(input, '85');
    expect(screen.getByRole('alert')).toHaveTextContent('büyükten küçüğe sıralı');
    expect(screen.getByRole('button', { name: 'Kaydet' })).toBeDisabled();
  });

  it('R21_2_WeightsTotalMustBe100', async () => {
    const user = userEvent.setup();
    renderPanel();
    const midterm = await screen.findByLabelText('Vize Ağırlığı');
    await user.clear(midterm);
    await user.type(midterm, '30');
    expect(screen.getByText(/Vize \+ Final Toplamı: 90%/)).toHaveClass('text-red-600');
    expect(screen.getByRole('button', { name: 'Kaydet' })).toBeDisabled();
  });

  it('R21_2_MakeUpWeightFollowsFinalOnSave', async () => {
    const user = userEvent.setup();
    updatePolicy.mockResolvedValue(policy);
    renderPanel();
    const midterm = await screen.findByLabelText('Vize Ağırlığı');
    const final = screen.getByLabelText('Final Ağırlığı');
    await user.clear(midterm);
    await user.type(midterm, '50');
    await user.clear(final);
    await user.type(final, '50');
    await user.type(screen.getByLabelText('Gerekçe'), 'Ağırlık değişikliği');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(updatePolicy).toHaveBeenCalledTimes(1));
    expect(updatePolicy.mock.calls[0][0]).toMatchObject({ midtermWeight: 50, finalWeight: 50, makeUpWeight: 50 });
  });

  it('T2_Y6_11_NewVersionRequiresReason', async () => {
    const user = userEvent.setup();
    renderPanel();
    await user.click(await screen.findByRole('button', { name: 'Kaydet' }));
    expect(screen.getByRole('alert')).toHaveTextContent('Not kuralı sürümü için gerekçe girilmelidir.');
    expect(updatePolicy).not.toHaveBeenCalled();
  });

  it('T2_Y6_11_SaveSendsEffectiveTermMakeUpPolicyAndReason', async () => {
    const user = userEvent.setup();
    updatePolicy.mockResolvedValue(policy);
    renderPanel();
    await screen.findByRole('option', { name: '2026-2027 Bahar' });
    expect(screen.queryByRole('option', { name: '2026-2027 Güz' })).not.toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('Yürürlük dönemi'), 'term-spring');
    await user.selectOptions(screen.getByLabelText('Bütünleme politikası'), 'OnlyIfHigher');
    await user.type(screen.getByLabelText('Gerekçe'), ' Kurul kararı ');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(updatePolicy).toHaveBeenCalledTimes(1));
    expect(updatePolicy.mock.calls[0][0]).toMatchObject({ effectiveTermId: 'term-spring', makeUpPolicy: 'OnlyIfHigher', reason: 'Kurul kararı' });
  });

  it('T2_Y6_11_VersionHistoryListsVersionTermAndAuthor', async () => {
    renderPanel();
    const table = within(await screen.findByRole('table'));
    expect(table.getByText('2026-2027 Güz')).toBeInTheDocument();
    expect(table.getByText('Dekan Kullanıcı')).toBeInTheDocument();
    expect(table.getByText('İlk kural')).toBeInTheDocument();
  });

  it('T2_Y6_11_VersionHistoryShowsEmptyAndErrorStates', async () => {
    const user = userEvent.setup();
    vi.mocked(adminApi.getGradingPolicyVersions).mockRejectedValueOnce(new Error('Sürümler alınamadı.')).mockResolvedValue([]);
    renderPanel();
    expect(await screen.findByText('Sürümler alınamadı.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Tekrar Dene' }));
    expect(await screen.findByText('Sürüm yok.')).toBeInTheDocument();
  });

  it('T2_Y6_11_DeanOfMultipleFacultiesSendsFacultyId', async () => {
    const user = userEvent.setup();
    authStore.setSession('t', dean({ managedFacultyIds: ['f1', 'f2'] }));
    updatePolicy.mockResolvedValue(policy);
    renderPanel();
    await user.selectOptions(await screen.findByLabelText('Fakülte'), 'f2');
    await waitFor(() => expect(getPolicy).toHaveBeenLastCalledWith('f2'));
    await user.type(await screen.findByLabelText('Gerekçe'), 'Kurul kararı');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(updatePolicy).toHaveBeenCalledTimes(1));
    expect(updatePolicy.mock.calls[0][0].facultyId).toBe('f2');
    authStore.clear();
  });
});
