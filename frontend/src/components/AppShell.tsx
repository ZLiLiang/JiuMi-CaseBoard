import { NavLink, Outlet } from 'react-router-dom';
import {
  Calculator,
  FolderPlus,
  Globe,
  LayoutDashboard,
  LogOut,
  ShieldCheck,
} from 'lucide-react';
import { useAuth } from '../auth/AuthContext';
import { useI18n } from '../i18n/I18nContext';

export function AppShell() {
  const { user, isEditor, logout } = useAuth();
  const { t, toggleLang } = useI18n();

  const navLinkClass = ({ isActive }: { isActive: boolean }) =>
    `flex items-center gap-3 rounded-lg px-3 py-2.5 text-sm font-medium transition-colors ${
      isActive
        ? 'bg-slate-900 text-white shadow-xs'
        : 'text-slate-600 hover:bg-slate-100 hover:text-slate-900'
    }`;

  return (
    <div className="min-h-screen flex bg-slate-50 text-slate-900">
      <aside className="w-64 shrink-0 border-r border-slate-200 bg-white flex flex-col">
        <div className="px-5 py-5 border-b border-slate-100">
          <div className="flex items-center gap-2.5">
            <div className="h-9 w-9 rounded-lg bg-slate-900 text-white flex items-center justify-center">
              <ShieldCheck className="h-5 w-5" />
            </div>
            <div className="min-w-0">
              <div className="font-semibold text-slate-900 truncate">{t.brandName}</div>
              <div className="text-[11px] text-slate-500 truncate">{t.offlineBadge}</div>
            </div>
          </div>
        </div>

        <nav className="flex-1 px-3 py-4 space-y-1" aria-label="Primary Navigation">
          <NavLink to="/" end className={navLinkClass}>
            <LayoutDashboard className="h-4 w-4 shrink-0" />
            <span>{t.nav.dashboard}</span>
          </NavLink>

          {isEditor && (
            <NavLink to="/cases/new" className={navLinkClass}>
              <FolderPlus className="h-4 w-4 shrink-0" />
              <span>{t.nav.newCase}</span>
            </NavLink>
          )}

          <NavLink to="/severance" className={navLinkClass}>
            <Calculator className="h-4 w-4 shrink-0" />
            <span>{t.nav.severance}</span>
          </NavLink>
        </nav>

        <div className="p-3 border-t border-slate-100 space-y-2.5">
          {user && (
            <div className="rounded-lg bg-slate-50 px-3 py-2 border border-slate-100">
              <div className="flex items-center justify-between gap-2">
                <span className="text-sm font-medium text-slate-900 truncate">{user.username}</span>
                <span
                  className={`inline-flex items-center rounded-full px-2 py-0.5 text-[11px] font-medium ${
                    isEditor
                      ? 'bg-blue-50 text-blue-700 ring-1 ring-blue-600/20'
                      : 'bg-slate-200/80 text-slate-700'
                  }`}
                >
                  {t.roles[user.role]}
                </span>
              </div>
            </div>
          )}

          <div className="flex items-center gap-2">
            <button
              type="button"
              onClick={toggleLang}
              className="flex-1 inline-flex items-center justify-center gap-1.5 rounded-lg border border-slate-200 bg-white px-2.5 py-2 text-xs font-medium text-slate-700 hover:bg-slate-100 transition-colors cursor-pointer"
            >
              <Globe className="h-3.5 w-3.5 text-slate-500" />
              <span>{t.langSwitchLabel}</span>
            </button>
            <button
              type="button"
              onClick={() => void logout()}
              className="flex-1 inline-flex items-center justify-center gap-1.5 rounded-lg border border-slate-200 bg-white px-2.5 py-2 text-xs font-medium text-slate-700 hover:bg-red-50 hover:text-red-700 hover:border-red-200 transition-colors cursor-pointer"
            >
              <LogOut className="h-3.5 w-3.5" />
              <span>{t.nav.signOut}</span>
            </button>
          </div>
        </div>
      </aside>

      <main className="flex-1 min-w-0 p-8">
        <Outlet />
      </main>
    </div>
  );
}
