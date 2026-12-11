/* Gerçek sınav verileriyle başarı analiz raporunu sunar. */
import { FileStack, Printer, RefreshCw } from 'lucide-react';
import { useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { LoadingState } from '../../components/ui/State';
import { useAnalysis } from '../../hooks/useExams';
import type { AnalysisResponse } from '../../types/api';
import { ChoiceDistributionCard } from './ChoiceDistributionCard';
import { ClassDistributions } from './ClassDistributions';
import { ExamCommentaryCard } from './ExamCommentaryCard';
import { formatNumber } from './formatNumber';
import { ItemAnalysisTable } from './ItemAnalysisTable';
import { OpenEndedDistributionCard } from './OpenEndedDistributionCard';
import { OutcomeTable } from './OutcomeTable';
import { QuestionSuccessCard } from './QuestionSuccessCard';
import { ReportDownloads } from './ReportDownloads';
import { ReportInfoCard } from './ReportInfoCard';
import { StudentPerformanceCard } from './StudentPerformanceCard';
import { SummaryCards } from './SummaryCards';
import { usePageTour } from '../tour/usePageTour';
import { PAGE_TOURS } from '../tour/tourSteps';

export function AnalysisPage() {
  usePageTour(PAGE_TOURS.analysis);
  const { examId = '', courseId = '', examType = '' } = useParams();
  const navigate = useNavigate();
  const [studentId, setStudentId] = useState('');
  const analysis = useAnalysis(examId, studentId || undefined);

  if (analysis.isLoading) return <LoadingState label="Analiz verileri yükleniyor..." />;
  if (analysis.isError || !analysis.data) {
    return (
      <Card className="p-8">
        <h1 className="text-lg font-bold text-ink">Analiz verileri yüklenemedi</h1>
        <p className="mt-2 text-sm text-slate-500">{analysis.error instanceof Error ? analysis.error.message : 'Sınav tamamlanmamış veya analiz verisi bulunamadı.'}</p>
        <Button className="mt-5" onClick={() => analysis.refetch()}><RefreshCw size={16} /> Tekrar Dene</Button>
      </Card>
    );
  }
  const data = analysis.data;

  return (
    <div className="analysis-page grid gap-5">
      <div className="flex flex-col justify-between gap-4 lg:flex-row lg:items-end">
        <div>
          <h1 className="text-2xl font-bold text-ink">Sınav Başarı Analiz Raporu</h1>
          <p className="mt-1 text-sm text-slate-500">{data.general.courseCode} — {data.general.courseName} / {data.general.examType}</p>
        </div>
        <div className="flex flex-wrap items-start gap-2 print:hidden">
          <Button variant="secondary" onClick={() => window.print()}><Printer size={16} /> Yazdır</Button>
          <Button variant="secondary" data-tour="sample-papers" onClick={() => navigate(`/course/${courseId}/exam/${examType}/sample-papers/${examId}`)}>
            <FileStack size={16} /> Örnek Kâğıtlar
          </Button>
          <ReportDownloads target="analysis" id={examId} />
        </div>
      </div>
      <SummaryCards summary={data.summary} />
      <div className="grid gap-5 lg:grid-cols-[0.8fr_1.2fr]">
        <GeneralInfoCard general={data.general} />
        <StudentPerformanceCard
          students={data.students}
          studentId={studentId}
          onSelect={setStudentId}
          selected={data.selectedStudent}
          isFetching={analysis.isPlaceholderData}
        />
      </div>
      <ScoreDistributionCard data={data} />
      <ClassDistributions letters={data.letterDistribution ?? []} ranges={data.scoreRanges ?? []} />
      {(data.general.examFormat === 'Çoktan Seçmeli' || data.questions.length > 0) && <QuestionSuccessCard questions={data.questions} />}
      <ItemAnalysisTable questions={data.questions} />
      {data.general.examFormat !== 'Açık Uçlu' && <ChoiceDistributionCard items={data.choices} />}
      <OpenEndedDistributionCard items={data.openEndedDistributions ?? []} />
      <OutcomeTable outcomes={data.learningOutcomes} threshold={data.summary.outcomeSuccessThreshold} />
      <ExamCommentaryCard examId={examId} courseId={courseId} />
      <ReportInfoCard examId={examId} />
      <div className="flex justify-start print:hidden"><Button variant="secondary" onClick={() => navigate(`/course/${courseId}`)}>Derse Geri Dön</Button></div>
    </div>
  );
}

function GeneralInfoCard({ general }: { general: AnalysisResponse['general'] }) {
  const rows = [
    ['Ders Adı', general.courseName],
    ['Ders Kodu', general.courseCode],
    ['Sınav Türü', general.examType],
    ['Sınav Formatı', general.examFormat],
    ['Soru Sayısı', formatNumber(general.questionCount)],
    ['Maks. Puan', formatNumber(general.maximumScore)],
  ];
  return (
    <Card className="p-5">
      <h2 className="text-base font-bold text-ink">Genel Bilgiler</h2>
      <div className="mt-5 grid gap-3 text-sm">
        {rows.map(([label, value]) => (
          <div className="flex justify-between gap-4 border-b border-slate-100 pb-2" key={label}>
            <span className="text-slate-500">{label}</span>
            <strong className="text-right text-slate-700">{value}</strong>
          </div>
        ))}
      </div>
    </Card>
  );
}

function ScoreDistributionCard({ data }: { data: AnalysisResponse }) {
  return (
    <Card className="p-5">
      <h2 className="text-base font-bold text-ink">Puan Dağılımı Grafiği</h2>
      <p className="mt-1 text-sm text-slate-500">Öğrenci puan aralıklarına göre frekans dağılımı</p>
      <div className="mt-5 h-64">
        <ResponsiveContainer width="100%" height="100%">
          <BarChart data={data.scoreDistribution}>
            <CartesianGrid strokeDasharray="3 3" vertical={false} />
            <XAxis dataKey="label" fontSize={11} />
            <YAxis allowDecimals={false} fontSize={11} />
            <Tooltip />
            <Bar dataKey="count" name="Öğrenci" fill="#3b82f6" radius={[4, 4, 0, 0]} />
          </BarChart>
        </ResponsiveContainer>
      </div>
      <div className="grid grid-cols-2 gap-3 border-t border-slate-100 pt-4 text-sm sm:grid-cols-4">
        <span>Min <strong>{formatNumber(data.summary.minimum)}</strong></span>
        <span>Maks <strong>{formatNumber(data.summary.maximum)}</strong></span>
        <span>Medyan <strong>{formatNumber(data.summary.median)}</strong></span>
        <span>Std. Sapma <strong>{formatNumber(data.summary.standardDeviation)}</strong></span>
      </div>
    </Card>
  );
}
