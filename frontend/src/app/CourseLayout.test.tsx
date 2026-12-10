/* Dinamik breadcrumb: ders adı ve sınav türü gösterilir, sabit metin kalmaz (R7-5). */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';
import * as courseApi from '../services/courseApi';
import { CourseLayout } from './CourseLayout';

vi.mock('../services/courseApi', () => ({ getCourse: vi.fn() }));

describe('CourseLayout breadcrumb', () => {
  it('R7_5_BreadcrumbShowsCourseNameAndExamType', async () => {
    vi.mocked(courseApi.getCourse).mockResolvedValue({ id: 'c9', code: 'BIL301', name: 'Veri Yapıları', academicYearId: 'y', academicYear: '2026', instructorCount: 1, examCount: 1, termEvaluationAvailable: false, departmentId: 'd', department: 'Bölüm', termId: 't', term: '2026 Güz', termSeason: 'Fall', catalogCourseId: 'cc1', outcomeSetVersionId: null, canEdit: true, canManageStaff: true, canManageResponsibles: false, reportStatus: 'Draft', canSubmitReport: false, canWithdrawReport: false, reportRevisionNote: null, reportSubmittedAt: null, reportLocked: false });
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(<QueryClientProvider client={client}><MemoryRouter initialEntries={['/course/c9/exam/Final/grades']}><Routes><Route path="/course/:courseId/exam/:examType/grades" element={<CourseLayout step="Not Düzenleme"><p /></CourseLayout>} /></Routes></MemoryRouter></QueryClientProvider>);
    const link = await screen.findByRole('link', { name: 'Veri Yapıları' });
    expect(link).toHaveAttribute('href', '/course/c9');
    expect(screen.getByText('Final')).toBeInTheDocument();
    expect(screen.getByText('Not Düzenleme')).toBeInTheDocument();
    expect(screen.queryByText('Ayrık Matematik')).not.toBeInTheDocument();
  });
});
