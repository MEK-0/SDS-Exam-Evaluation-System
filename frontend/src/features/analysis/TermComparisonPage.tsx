// Aynı katalog dersinin dönemlerini tablo ve grafikle karşılaştırır.
import { useNavigate, useParams } from 'react-router-dom';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useTermComparison } from '../../hooks/useCatalog';
import { useCourse } from '../../hooks/useCourses';
import { ReportDownloads } from './ReportDownloads';
import { TermComparisonCharts } from './TermComparisonCharts';
import { DefinitionChanges, OutcomeComparisonTable, TermSummaryTable } from './TermComparisonTables';

export function TermComparisonPage() {
  const { courseId = '' } = useParams();
  const navigate = useNavigate();
  const course = useCourse(courseId);
  const comparison = useTermComparison(course.data?.catalogCourseId ?? '');

  if (course.isLoading || comparison.isLoading) return <LoadingState label="Dönem karşılaştırması yükleniyor..." />;
  if (course.isError || comparison.isError || !comparison.data) {
    const error = course.error ?? comparison.error;
    return (
      <Card className="p-6">
        <p role="alert" className="text-sm text-red-700">{error?.message || 'Dönem karşılaştırması alınamadı.'}</p>
        <Button className="mt-4" onClick={() => (course.isError ? course.refetch() : comparison.refetch())}>Tekrar Dene</Button>
      </Card>
    );
  }

  const data = comparison.data;

  return (
    <div className="grid min-w-0 grid-cols-1 gap-6">
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div>
          <h1 className="text-[28px] font-semibold text-ink">Dönem Karşılaştırması</h1>
          <p className="mt-1 text-sm text-slate-500">{data.courseCode} — {data.courseName} · {data.departmentName}</p>
        </div>
        {data.canCompare && <ReportDownloads target="comparison" id={data.catalogCourseId} />}
      </div>
      {!data.canCompare ? (
        <Card className="p-6">
          <EmptyState title="Karşılaştırılacak dönem yok" description={data.message ?? 'Karşılaştırma için en az iki dönem gerekir.'} />
        </Card>
      ) : (
        <>
          {data.hasMultipleOutcomeVersions && (
            <p role="note" className="rounded-lg border border-amber-200 bg-amber-50 p-4 text-sm text-amber-800">
              Dönemler farklı öğrenme çıktısı sürümleri kullanıyor. Farklı sürümlerin çıktıları ayrı satırlarda gösterilir.
            </p>
          )}
          <TermSummaryTable terms={data.terms} />
          <TermComparisonCharts terms={data.terms} outcomes={data.outcomes} />
          <OutcomeComparisonTable terms={data.terms} outcomes={data.outcomes} />
          <DefinitionChanges changes={data.definitionChanges} />
        </>
      )}
      <div className="flex justify-start">
        <Button variant="ghost" onClick={() => navigate(`/course/${courseId}/term-analysis`)}>Geri</Button>
      </div>
    </div>
  );
}
