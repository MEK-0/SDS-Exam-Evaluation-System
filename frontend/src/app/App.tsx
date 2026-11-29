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
import { GradeEditingPage } from '../features/exams/GradeEditingPage';
import { LearningOutcomePlaceholderPage } from '../features/exams/LearningOutcomePlaceholderPage';
import { AnalysisPage } from '../features/analysis/AnalysisPage';
import { TermAnalysisPage } from '../features/analysis/TermAnalysisPage';
import { AdminPage } from '../features/admin/AdminPage';
import { authStore } from '../services/authStore';
import { ManagementRoute } from './ManagementRoute';

function ProtectedRoute({ children }: { children: JSX.Element }) { return authStore.getToken() ? children : <Navigate to="/login" replace />; }

export function App() { return <BrowserRouter><Routes><Route path="/login" element={<LoginPage />} /><Route path="/forgot-password" element={<ForgotPasswordPage />} /><Route path="/change-password" element={<ProtectedRoute><ChangePasswordPage /></ProtectedRoute>} /><Route path="/" element={<Navigate to="/dashboard" replace />} /><Route path="/dashboard" element={<ProtectedRoute><AppLayout><DashboardPage /></AppLayout></ProtectedRoute>} /><Route path="/course/:courseId" element={<ProtectedRoute><AppLayout breadcrumbs={[{ label: 'Ayrık Matematik' }]}><CoursePage /></AppLayout></ProtectedRoute>} /><Route path="/course/:courseId/exam/:examType/new" element={<ProtectedRoute><AppLayout breadcrumbs={[{ label: 'Ayrık Matematik', href: '/course/bm-201' }, { label: 'Vize' }, { label: 'Yeni Sınav Girişi' }]}><NewExamPage /></AppLayout></ProtectedRoute>} /><Route path="/course/:courseId/exam/:examType/answer-key" element={<ProtectedRoute><AppLayout breadcrumbs={[{ label: 'Ayrık Matematik', href: '/course/bm-201' }, { label: 'Vize' }, { label: 'Cevap Anahtarı' }]}><AnswerKeyPage /></AppLayout></ProtectedRoute>} /><Route path="/course/:courseId/exam/:examType/matching" element={<ProtectedRoute><AppLayout breadcrumbs={[{ label: 'Ayrık Matematik' }, { label: 'Veri Eşleştirme' }]}><StudentMatchingPage /></AppLayout></ProtectedRoute>} /><Route path="/course/:courseId/exam/:examType/grades" element={<ProtectedRoute><AppLayout breadcrumbs={[{ label: 'Ayrık Matematik' }, { label: 'Not Düzenleme' }]}><GradeEditingPage /></AppLayout></ProtectedRoute>} /><Route path="/course/:courseId/exam/:examType/learning-outcomes" element={<ProtectedRoute><AppLayout breadcrumbs={[{ label: 'Ayrık Matematik' }, { label: 'Öğrenme Çıktıları' }]}><LearningOutcomePlaceholderPage /></AppLayout></ProtectedRoute>} /><Route path="/course/:courseId/exam/:examType/analysis/:examId" element={<ProtectedRoute><AppLayout breadcrumbs={[{ label: 'Ayrık Matematik', href: '/course/bm-201' }, { label: 'Analiz Raporu' }]}><AnalysisPage /></AppLayout></ProtectedRoute>} /><Route path="/course/:courseId/term-analysis" element={<ProtectedRoute><AppLayout breadcrumbs={[{ label: "Ayrık Matematik" }, { label: "Dönem Analiz Raporu" }]}><TermAnalysisPage /></AppLayout></ProtectedRoute>} /><Route path="/admin" element={<Navigate to="/yonetim" replace />} /><Route path="/yonetim" element={<ManagementRoute><AppLayout breadcrumbs={[{ label: 'Yönetim Paneli' }]}><AdminPage /></AppLayout></ManagementRoute>} /><Route path="*" element={<Navigate to="/dashboard" replace />} /></Routes></BrowserRouter>; }
