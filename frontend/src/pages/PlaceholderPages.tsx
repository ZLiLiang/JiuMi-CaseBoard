import { useParams } from 'react-router-dom';
import { useAuth } from '../auth/AuthContext';
import { useI18n } from '../i18n/I18nContext';

function PlaceholderCard({ title, description }: { title: string; description: string }) {
  return (
    <div className="max-w-4xl">
      <div className="rounded-2xl border border-slate-200 bg-white p-8 shadow-xs">
        <h1 className="text-xl font-semibold text-slate-900">{title}</h1>
        <p className="mt-2 text-sm text-slate-500">{description}</p>
      </div>
    </div>
  );
}

export function DashboardPlaceholderPage() {
  const { t } = useI18n();
  return <PlaceholderCard title={t.placeholders.dashboardTitle} description={t.placeholders.dashboardDesc} />;
}

export function NewCasePlaceholderPage() {
  const { t } = useI18n();
  const { isEditor } = useAuth();
  if (!isEditor) {
    return <PlaceholderCard title={t.placeholders.newCaseTitle} description={t.placeholders.viewerRestricted} />;
  }
  return <PlaceholderCard title={t.placeholders.newCaseTitle} description={t.placeholders.newCaseDesc} />;
}

export function CaseWorkspacePlaceholderPage() {
  const { id } = useParams();
  const { t } = useI18n();
  return (
    <PlaceholderCard
      title={`${t.placeholders.caseWorkspaceTitle}${id ? ` #${id}` : ''}`}
      description={t.placeholders.caseWorkspaceDesc}
    />
  );
}

export function OcrWorkbenchPlaceholderPage() {
  const { id } = useParams();
  const { t } = useI18n();
  return (
    <PlaceholderCard
      title={`${t.placeholders.ocrWorkbenchTitle}${id ? ` #${id}` : ''}`}
      description={t.placeholders.ocrWorkbenchDesc}
    />
  );
}

export function SeverancePlaceholderPage() {
  const { t } = useI18n();
  return <PlaceholderCard title={t.placeholders.severanceTitle} description={t.placeholders.severanceDesc} />;
}
