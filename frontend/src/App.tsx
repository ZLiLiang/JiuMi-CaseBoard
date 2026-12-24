import { Navigate, Route, Routes } from 'react-router-dom';
import { AuthProvider, useAuth } from './auth/AuthContext';
import { AppShell } from './components/AppShell';
import { I18nProvider } from './i18n/I18nContext';
import { LoginPage } from './pages/LoginPage';
import {
  CaseWorkspacePlaceholderPage,
  DashboardPlaceholderPage,
  NewCasePlaceholderPage,
  OcrWorkbenchPlaceholderPage,
  SeverancePlaceholderPage,
} from './pages/PlaceholderPages';

function AppRoutes() {
  const { user, loading } = useAuth();

  if (loading) {
    return (
      <div className="min-h-screen flex items-center justify-center bg-slate-50 text-sm text-slate-500">
        Loading...
      </div>
    );
  }

  if (!user) {
    return (
      <Routes>
        <Route path="/login" element={<LoginPage />} />
        <Route path="*" element={<LoginPage />} />
      </Routes>
    );
  }

  return (
    <Routes>
      <Route element={<AppShell />}>
        <Route path="/" element={<DashboardPlaceholderPage />} />
        <Route path="/cases/new" element={<NewCasePlaceholderPage />} />
        <Route path="/cases/:id" element={<CaseWorkspacePlaceholderPage />} />
        <Route path="/cases/:id/ocr" element={<OcrWorkbenchPlaceholderPage />} />
        <Route path="/severance" element={<SeverancePlaceholderPage />} />
        <Route path="/login" element={<Navigate to="/" replace />} />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Route>
    </Routes>
  );
}

export function App() {
  return (
    <I18nProvider>
      <AuthProvider>
        <AppRoutes />
      </AuthProvider>
    </I18nProvider>
  );
}
