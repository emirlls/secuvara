import { type ReactNode, useEffect } from 'react';
import { type Permission, type Session, type SessionUser, send, sessionEnded, useApi } from './api';
import { Load } from './components/Feedback';
import { type Language, LanguageContext, type TextKey, useTexts } from './i18n';
import { AccountPage } from './pages/Account';
import { AuditPage } from './pages/Audit';
import { CoveragePage } from './pages/Coverage';
import { IncidentPage } from './pages/Incident';
import { IncidentsPage } from './pages/Incidents';
import { MailPage } from './pages/Mail';
import { NetworkPage } from './pages/Network';
import { OverviewPage } from './pages/Overview';
import { PentestPage } from './pages/Pentest';
import { PentestsPage } from './pages/Pentests';
import { ReportsPage } from './pages/Reports';
import { RulesPage } from './pages/Rules';
import { SettingsPage } from './pages/Settings';
import { UsersPage } from './pages/Users';
import { RequiredMfaPage, SetupPage, SignInPage } from './pages/Welcome';
import { Link, navigate, usePath } from './router';
import { SessionContext } from './session';

interface Page {
  path: string;
  title: TextKey;
  permission?: Permission;
  content: ReactNode;
}

const pages: Page[] = [
  { path: '/', title: 'nav.overview', permission: 'viewIncidents', content: <OverviewPage /> },
  { path: '/incidents', title: 'nav.incidents', permission: 'viewIncidents', content: <IncidentsPage /> },
  { path: '/network', title: 'nav.network', permission: 'viewIncidents', content: <NetworkPage /> },
  { path: '/reports', title: 'nav.reports', permission: 'viewIncidents', content: <ReportsPage /> },
  { path: '/coverage', title: 'nav.coverage', permission: 'viewIncidents', content: <CoveragePage /> },
  { path: '/pentests', title: 'nav.pentests', permission: 'viewIncidents', content: <PentestsPage /> },
  { path: '/rules', title: 'nav.rules', permission: 'viewIncidents', content: <RulesPage /> },
  { path: '/mail', title: 'nav.mail', permission: 'manageSettings', content: <MailPage /> },
  { path: '/settings', title: 'nav.settings', permission: 'manageSettings', content: <SettingsPage /> },
  { path: '/users', title: 'nav.users', permission: 'manageUsers', content: <UsersPage /> },
  { path: '/audit', title: 'nav.audit', permission: 'viewAudit', content: <AuditPage /> },
  { path: '/account', title: 'nav.account', content: <AccountPage /> },
];

export function App() {
  const session = useApi<Session>('/session');
  const { reload } = session;
  const path = usePath();
  const language = session.data ? languageOf(session.data) : browserLanguage();
  const theme = session.data?.theme ?? 'system';

  useEffect(() => {
    const listener = () => void reload();
    sessionEnded.addEventListener('ended', listener);
    return () => sessionEnded.removeEventListener('ended', listener);
  }, [reload]);

  useEffect(() => {
    document.documentElement.lang = language;
    document.documentElement.dataset.theme = theme;
  }, [language, theme]);

  async function open() {
    if (path === '/setup') {
      navigate('/');
    }

    await reload();
  }

  return (
    <LanguageContext value={language}>
      <Load from={session}>
        {({ state, user }) => {
          if (!user) {
            return state === 'setupRequired' || path === '/setup' ? (
              <SetupPage onDone={open} />
            ) : (
              <SignInPage onDone={open} />
            );
          }

          return (
            <SessionContext value={{ user, reload }}>
              {state === 'mfaSetupRequired' ? <RequiredMfaPage onDone={open} /> : <Panel user={user} path={path} />}
            </SessionContext>
          );
        }}
      </Load>
    </LanguageContext>
  );
}

function Panel({ user, path }: { user: SessionUser; path: string }) {
  const { t } = useTexts();
  const mayOpen = (page: Page) => !page.permission || user.permissions.includes(page.permission);
  const [, list, id] = /^(\/incidents|\/pentests)\/(\d+)$/.exec(path) ?? [];
  const page = pages.find((candidate) => candidate.path === (list ?? path));
  const title = t(page?.title ?? 'app.notFound');

  useEffect(() => {
    document.title = `${title} - Secuvara`;
  }, [title]);

  async function signOut() {
    await send('DELETE', '/session').catch(() => undefined);
    sessionEnded.dispatchEvent(new Event('ended'));
  }

  return (
    <div className="panel">
      <a className="skip" href="#content">
        {t('app.skip')}
      </a>
      <nav aria-label={t('nav.label')}>
        <p className="brand">
          <img src="/icon.svg" alt="" width="28" height="28" /> Secuvara
        </p>
        <ul>
          {pages.filter(mayOpen).map((candidate) => (
            <li key={candidate.path}>
              <Link href={candidate.path} aria-current={candidate === page ? 'page' : undefined}>
                {t(candidate.title)}
              </Link>
            </li>
          ))}
        </ul>
        <button type="button" onClick={() => void signOut()}>
          {t('nav.signOut')}
        </button>
      </nav>
      <main id="content" tabIndex={-1}>
        {!page ? (
          <p>{t('app.notFound')}</p>
        ) : !mayOpen(page) ? (
          <p>{t('app.noPermission')}</p>
        ) : id && list === '/incidents' ? (
          <IncidentPage key={id} id={id} />
        ) : id && list === '/pentests' ? (
          <PentestPage key={id} id={id} />
        ) : (
          page.content
        )}
      </main>
    </div>
  );
}

// Before the setup, nobody has chosen a default yet.
function languageOf(session: Session): Language {
  return session.state === 'setupRequired' ? browserLanguage() : session.language;
}

function browserLanguage(): Language {
  return navigator.language.startsWith('tr') ? 'tr' : 'en';
}
