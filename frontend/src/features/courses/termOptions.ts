// Fakültenin ders açılabilir (açık) dönemlerini seçim listesine dönüştürür.
import type { FacultyNode, TermSeason } from '../../types/api';

export interface TermOption {
  id: string;
  academicYearId: string;
  season: TermSeason;
  label: string;
}

export function seasonLabel(season: TermSeason): string {
  return season === 'Fall' ? 'Güz' : 'Bahar';
}

export function openTermOptions(faculty: FacultyNode): TermOption[] {
  return faculty.academicYears
    .flatMap(year => year.terms)
    .filter(term => term.status === 'Open')
    .map(term => ({
      id: term.id,
      academicYearId: term.academicYearId,
      season: term.season,
      label: `${term.academicYear} ${seasonLabel(term.season)}`,
    }));
}
