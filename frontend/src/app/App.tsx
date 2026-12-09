/* Uygulama rotalarını ve ortak sayfa düzenini tanımlar. */
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom';
import { AppLayout } from '../components/layout/AppLayout';
import { LoginPage } from '../features/auth/LoginPage';
import { ForgotPasswordPage } from '../features/auth/ForgotPasswordPage';
import { ChangePasswordPage } from '../features/auth/ChangePasswordPage';
import { DashboardPage } from '../features/courses/DashboardPage';
import { CoursePage } from '../features/courses/CoursePage';
import { NewExamPage } from '../features/exams/NewExamPage';
import { AnswerKeyPage } from '../features/exams/AnswerKeyPage';
import { StudentMatchingPage } from '../features/exams/StudentMatchingPage';
import { WizardStepGuard } from '../features/exams/WizardStepGuard';
import { MixedOpenScoresPage } from '../features/exams/MixedOpenScoresPage';
import { GradeEditingPage } from '../features/exams/GradeEditingPage';
import { LearningOutcomePlaceholderPage } from '../features/exams/LearningOutcomePlaceholderPage';
import { AnalysisPage } from '../features/analysis/AnalysisPage';
import { TermAnalysisPage } from '../features/analysis/TermAnalysisPage';
import { TermComparisonPage } from '../features/analysis/TermComparisonPage';
import { QuestionBankPage } from '../features/questions/QuestionBankPage';
import { CourseFilePage } from '../features/reports/CourseFilePage';
import { CourseOutcomeReportPage } from '../features/reports/CourseOutcomeReportPage';
import { ManagementReportsPage } from '../features/reports/ManagementReportsPage';
import { SamplePapersPage } from '../features/reports/SamplePapersPage';
import { StudentReportPage } from '../features/reports/StudentReportPage';
import { AdminPage } from '../features/admin/AdminPage';
import { BolognaPage } from '../features/bologna/BolognaPage';
import { CourseLayout } from './CourseLayout';
import { ManagementRoute } from './ManagementRoute';
import { DepartmentEvaluationPage } from '../features/reports/DepartmentEvaluationPage';
import { ProtectedRoute } from './ProtectedRoute';

export function App() { return <BrowserRouter><Routes><Route path="/login" element={<LoginPage />} /><Route path="/forgot-password" element={<ForgotPasswordPage />} /><Route path="/change-password" element={<ProtectedRoute><ChangePasswordPage /></ProtectedRoute>} /><Route path="/" element={<Navigate to="/dashboard" replace />} /><Route path="/dashboard" element={<ProtectedRoute><AppLayout><DashboardPage /></AppLayout></ProtectedRoute>} /><Route path="/course/:courseId" element={<ProtectedRoute><CourseLayout><CoursePage /></CourseLayout></ProtectedRoute>} /><Route path="/course/:courseId/exam/:examType/new" element={<ProtectedRoute><CourseLayout step="Yeni Sınav Girişi"><NewExamPage /></CourseLayout></ProtectedRoute>} /><Route path="/course/:courseId/exam/:examType/answer-key" element={<ProtectedRoute><CourseLayout step="Cevap Anahtarı"><WizardStepGuard step={2}><AnswerKeyPage /></WizardStepGuard></CourseLayout></ProtectedRoute>} /><Route path="/course/:courseId/exam/:examType/matching" element={<ProtectedRoute><CourseLayout step="Veri Eşleştirme"><WizardStepGuard step={3}><StudentMatchingPage /></WizardStepGuard></CourseLayout></ProtectedRoute>} /><Route path="/course/:courseId/exam/:examType/open-scores" element={<ProtectedRoute><CourseLayout step="Açık Uçlu Puanlar"><WizardStepGuard step={4}><MixedOpenScoresPage /></WizardStepGuard></CourseLayout></ProtectedRoute>} /><Route path="/course/:courseId/exam/:examType/grades" element={<ProtectedRoute><CourseLayout step="Not Düzenleme"><WizardStepGuard step={4}><GradeEditingPage /></WizardStepGuard></CourseLayout></ProtectedRoute>} /><Route path="/course/:courseId/exam/:examType/learning-outcomes" element={<ProtectedRoute><CourseLayout step="Öğrenme Çıktıları"><WizardStepGuard step={5}><LearningOutcomePlaceholderPage /></WizardStepGuard></CourseLayout></ProtectedRoute>} /><Route path="/course/:courseId/exam/:examType/analysis/:examId" element={<ProtectedRoute><CourseLayout step="Analiz Raporu"><AnalysisPage /></CourseLayout></ProtectedRoute>} /><Route path="/course/:courseId/term-analysis" element={<ProtectedRoute><CourseLayout step="Dönem Analiz Raporu"><TermAnalysisPage /></CourseLayout></ProtectedRoute>} /><Route path="/course/:courseId/term-comparison" element={<ProtectedRoute><CourseLayout step="Dönem Karşılaştırması"><TermComparisonPage /></CourseLayout></ProtectedRoute>} /><Route path="/course/:courseId/reports/student" element={<ProtectedRoute><CourseLayout step="Öğrenci Raporu"><StudentReportPage /></CourseLayout></ProtectedRoute>} /><Route path="/course/:courseId/reports/outcomes" element={<ProtectedRoute><CourseLayout step="Öğrenme Çıktısı Raporu"><CourseOutcomeReportPage /></CourseLayout></ProtectedRoute>} /><Route path="/course/:courseId/course-file" element={<ProtectedRoute><CourseLayout step="Ders Değerlendirme Dosyası"><CourseFilePage /></CourseLayout></ProtectedRoute>} /><Route path="/course/:courseId/exam/:examType/sample-papers/:examId" element={<ProtectedRoute><CourseLayout step="Örnek Kâğıtlar"><SamplePapersPage /></CourseLayout></ProtectedRoute>} /><Route path="/bolum-degerlendirmesi" element={<ManagementRoute><AppLayout breadcrumbs={[{ label: 'Bölüm Değerlendirmesi' }]}><DepartmentEvaluationPage /></AppLayout></ManagementRoute>} /><Route path="/raporlar" element={<ManagementRoute><AppLayout breadcrumbs={[{ label: 'Kurum Raporları' }]}><ManagementReportsPage /></AppLayout></ManagementRoute>} /><Route path="/soru-bankasi" element={<ProtectedRoute><AppLayout breadcrumbs={[{ label: 'Soru Bankası' }]}><QuestionBankPage /></AppLayout></ProtectedRoute>} /><Route path="/admin" element={<Navigate to="/yonetim" replace />} /><Route path="/yonetim" element={<ManagementRoute><AppLayout breadcrumbs={[{ label: 'Yönetim Paneli' }]}><AdminPage /></AppLayout></ManagementRoute>} /><Route path="/yonetim/bologna" element={<ManagementRoute><AppLayout breadcrumbs={[{ label: 'Yönetim Paneli', href: '/yonetim' }, { label: 'Bologna İçe Aktarma' }]}><BolognaPage /></AppLayout></ManagementRoute>} /><Route path="*" element={<Navigate to="/dashboard" replace />} /></Routes></BrowserRouter>; }
