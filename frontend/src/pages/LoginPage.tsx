import { useState, type FormEvent } from 'react';
import { Globe, Lock, ShieldCheck, UserCheck, Eye } from 'lucide-react';
import { useAuth } from '../auth/AuthContext';
import { useI18n } from '../i18n/I18nContext';

export function LoginPage() {
  const { login } = useAuth();
  const { t, toggleLang } = useI18n();
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const handleAutofill = (u: string, p: string) => {
    setUsername(u);
    setPassword(p);
    setError(null);
  };

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setSubmitting(true);
    try {
      await login(username, password);
    } catch (err) {
      if (err instanceof Error && err.message === 'INVALID_CREDENTIALS') {
        setError(t.login.invalidCredentials);
      } else {
        setError(t.login.networkError);
      }
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="min-h-screen bg-slate-50 flex flex-col justify-between">
      <header className="w-full max-w-5xl mx-auto px-6 py-5 flex items-center justify-between">
        <div className="flex items-center gap-2.5">
          <div className="h-9 w-9 rounded-lg bg-slate-900 text-white flex items-center justify-center shadow-sm">
            <ShieldCheck className="h-5 w-5" />
          </div>
          <div>
            <div className="font-semibold text-slate-900 leading-tight">{t.brandName}</div>
            <div className="text-xs text-slate-500">{t.offlineBadge}</div>
          </div>
        </div>
        <button
          type="button"
          onClick={toggleLang}
          className="inline-flex items-center gap-1.5 rounded-lg border border-slate-200 bg-white px-3 py-1.5 text-sm font-medium text-slate-700 hover:bg-slate-100 transition-colors cursor-pointer"
        >
          <Globe className="h-4 w-4 text-slate-500" />
          <span>{t.langSwitchLabel}</span>
        </button>
      </header>

      <main className="flex-1 flex items-center justify-center px-4 py-8">
        <div className="w-full max-w-md bg-white rounded-2xl border border-slate-200/80 shadow-sm p-8">
          <div className="mb-6">
            <h1 className="text-2xl font-semibold text-slate-900 tracking-tight">
              {t.login.heading}
            </h1>
            <p className="mt-1.5 text-sm text-slate-500">{t.login.subtitle}</p>
          </div>

          <form onSubmit={handleSubmit} className="space-y-4">
            <div>
              <label htmlFor="username" className="block text-sm font-medium text-slate-700 mb-1.5">
                {t.login.username}
              </label>
              <input
                id="username"
                name="username"
                type="text"
                autoComplete="username"
                required
                value={username}
                onChange={(e) => setUsername(e.target.value)}
                placeholder={t.login.usernamePlaceholder}
                className="w-full rounded-lg border border-slate-300 px-3.5 py-2.5 text-sm text-slate-900 placeholder:text-slate-400 focus:border-blue-600 focus:outline-none focus:ring-2 focus:ring-blue-600/15"
              />
            </div>

            <div>
              <label htmlFor="password" className="block text-sm font-medium text-slate-700 mb-1.5">
                {t.login.password}
              </label>
              <input
                id="password"
                name="password"
                type="password"
                autoComplete="current-password"
                required
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                placeholder={t.login.passwordPlaceholder}
                className="w-full rounded-lg border border-slate-300 px-3.5 py-2.5 text-sm text-slate-900 placeholder:text-slate-400 focus:border-blue-600 focus:outline-none focus:ring-2 focus:ring-blue-600/15"
              />
            </div>

            {error && (
              <div
                role="alert"
                className="rounded-lg border border-red-200 bg-red-50 px-3.5 py-2.5 text-sm text-red-700"
              >
                {error}
              </div>
            )}

            <button
              type="submit"
              disabled={submitting}
              className="w-full inline-flex items-center justify-center gap-2 rounded-lg bg-slate-900 px-4 py-2.5 text-sm font-medium text-white hover:bg-slate-800 disabled:opacity-60 transition-colors cursor-pointer"
            >
              <Lock className="h-4 w-4" />
              <span>{submitting ? t.login.submitting : t.login.submit}</span>
            </button>
          </form>

          <div className="mt-6 pt-6 border-t border-slate-100">
            <p className="text-xs font-medium uppercase tracking-wider text-slate-400 mb-3">
              {t.login.demoSectionTitle}
            </p>
            <div className="grid grid-cols-1 gap-2.5">
              <button
                type="button"
                onClick={() => handleAutofill('hr', 'hr123')}
                className="flex items-center justify-between rounded-xl border border-slate-200 bg-slate-50/70 px-3.5 py-2.5 text-left hover:border-blue-300 hover:bg-blue-50/50 transition-colors cursor-pointer"
              >
                <div className="flex items-center gap-2.5">
                  <UserCheck className="h-4 w-4 text-blue-600 shrink-0" />
                  <div>
                    <div className="text-sm font-medium text-slate-900">{t.login.demoHrTitle}</div>
                    <div className="text-xs text-slate-500">{t.login.demoHrDesc}</div>
                  </div>
                </div>
                <span className="text-xs font-mono text-slate-400">hr / hr123</span>
              </button>

              <button
                type="button"
                onClick={() => handleAutofill('viewer', 'viewer123')}
                className="flex items-center justify-between rounded-xl border border-slate-200 bg-slate-50/70 px-3.5 py-2.5 text-left hover:border-slate-300 hover:bg-slate-100/80 transition-colors cursor-pointer"
              >
                <div className="flex items-center gap-2.5">
                  <Eye className="h-4 w-4 text-slate-600 shrink-0" />
                  <div>
                    <div className="text-sm font-medium text-slate-900">{t.login.demoViewerTitle}</div>
                    <div className="text-xs text-slate-500">{t.login.demoViewerDesc}</div>
                  </div>
                </div>
                <span className="text-xs font-mono text-slate-400">viewer / viewer123</span>
              </button>
            </div>
          </div>
        </div>
      </main>

      <footer className="py-4 text-center text-xs text-slate-400">
        {t.brandName} — {t.brandSubtitle}
      </footer>
    </div>
  );
}
