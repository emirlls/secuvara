import { type ReactNode, useEffect, useState } from 'react';
import { type Permission, type Session, type SessionUser, type Theme, send, sessionEnded, useApi } from './api';
import { Appearance } from './components/Appearance';
import { Load } from './components/Feedback';
import { Icon, type IconName } from './components/Icon';
import { type Language, LanguageContext, type TextKey, useTexts } from './i18n';
import { AccountPage } from './pages/Account';
import { AttackMapPage } from './pages/AttackMap';
import { AuditPage } from './pages/Audit';
import { BlocksPage } from './pages/Blocks';
import { CoveragePage } from './pages/Coverage';
import { IncidentPage } from './pages/Incident';
import { IncidentsPage } from './pages/Incidents';
import { LivePage } from './pages/Live';
import { MailPage } from './pages/Mail';
import { NetworkPage } from './pages/Network';
import { OverviewPage } from './pages/Overview';
import { PentestPage } from './pages/Pentest';
import { PentestsPage } from './pages/Pentests';
import { ReportsPage } from './pages/Reports';
import { RulesPage } from './pages/Rules';
import { SettingsPage } from './pages/Settings';
import { ThreatListsPage } from './pages/ThreatLists';
import { TrendsPage } from './pages/Trends';
import { UsersPage } from './pages/Users';
import { WebhooksPage } from './pages/Webhooks';
import { Brand, RequiredMfaPage, SetupPage, SignInPage } from './pages/Welcome';
import { Link, navigate, usePath } from './router';
import { SessionContext, useSession } from './session';

interface Page {
  path: string;
  title: TextKey;
  icon: IconName;
  permission?: Permission;
  content: ReactNode;
}

const account: Page = { path: '/account', title: 'nav.account', icon: 'account', content: <AccountPage /> };

const menu: { title: TextKey; pages: Page[] }[] = [
  {
    title: 'nav.watching',
    pages: [
      { path: '/', title: 'nav.overview', icon: 'overview', permission: 'viewIncidents', content: <OverviewPage /> },
      { path: '/incidents', title: 'nav.incidents', icon: 'incidents', permission: 'viewIncidents', content: <IncidentsPage /> },
      { path: '/blocks', title: 'nav.blocks', icon: 'blocks', permission: 'viewIncidents', content: <BlocksPage /> },
      { path: '/live', title: 'nav.live', icon: 'live', permission: 'viewIncidents', content: <LivePage /> },
      { path: '/trends', title: 'nav.trends', icon: 'trends', permission: 'viewIncidents', content: <TrendsPage /> },
      { path: '/network', title: 'nav.network', icon: 'network', permission: 'viewIncidents', content: <NetworkPage /> },
      { path: '/coverage', title: 'nav.coverage', icon: 'coverage', permission: 'viewIncidents', content: <CoveragePage /> },
    ],
  },
  {
    title: 'nav.checking',
    pages: [
      { path: '/reports', title: 'nav.reports', icon: 'reports', permission: 'viewIncidents', content: <ReportsPage /> },
      { path: '/pentests', title: 'nav.pentests', icon: 'pentests', permission: 'viewIncidents', content: <PentestsPage /> },
      { path: '/attack-map', title: 'nav.attackMap', icon: 'attackMap', permission: 'viewIncidents', content: <AttackMapPage /> },
      { path: '/rules', title: 'nav.rules', icon: 'rules', permission: 'viewIncidents', content: <RulesPage /> },
      { path: '/threat-lists', title: 'nav.threatLists', icon: 'threatLists', permission: 'manageSettings', content: <ThreatListsPage /> },
    ],
  },
  {
    title: 'nav.managing',
    pages: [
      { path: '/mail', title: 'nav.mail', icon: 'mail', permission: 'manageSettings', content: <MailPage /> },
      { path: '/webhooks', title: 'nav.webhooks', icon: 'webhooks', permission: 'manageSettings', content: <WebhooksPage /> },
      { path: '/settings', title: 'nav.settings', icon: 'settings', permission: 'manageSettings', content: <SettingsPage /> },
      { path: '/users', title: 'nav.users', icon: 'users', permission: 'manageUsers', content: <UsersPage /> },
      { path: '/audit', title: 'nav.audit', icon: 'audit', permission: 'viewAudit', content: <AuditPage /> },
    ],
  },
];

const pages = [...menu.flatMap((group) => group.pages), account];

export function App() {
  const session = useApi<Session>('/session');
  const { reload } = session;
  const path = usePath();

  // Before somebody signs in, nobody knows them well enough to store their choice.
  const [guest, setGuest] = useState<{ language?: Language; theme?: Theme }>({});
  const isGuest = !session.data?.user;
  const language = (isGuest && guest.language) || (session.data ? languageOf(session.data) : browserLanguage());
  const theme = (isGuest && guest.theme) || (session.data?.theme ?? 'system');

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
    // What somebody chose before is what they want to keep. The first administrator has no default to fall back on.
    const chosen = session.data?.state === 'setupRequired' ? { language, ...guest } : guest;

    if (chosen.language || chosen.theme) {
      const { user } = await send<Session>('GET', '/session');
      await savePreferences(user, chosen);
      setGuest({});
    }

    if (path === '/setup') {
      navigate('/');
    }

    await reload();
  }

  return (
    <LanguageContext value={language}>
      {session.data?.isDemo && <DemoLabel />}
      <Load from={session}>
        {({ state, user }) => {
          if (!user) {
            const appearance = (
              <Appearance
                theme={theme}
                onLanguage={(chosen) => setGuest({ ...guest, language: chosen })}
                onTheme={(chosen) => setGuest({ ...guest, theme: chosen })}
              />
            );

            return state === 'setupRequired' || path === '/setup' ? (
              <SetupPage appearance={appearance} onDone={open} />
            ) : (
              <SignInPage appearance={appearance} onDone={open} />
            );
          }

          return (
            <SessionContext value={{ user, reload }}>
              {state === 'mfaSetupRequired' ? <RequiredMfaPage onDone={open} /> : <Panel user={user} theme={theme} path={path} />}
            </SessionContext>
          );
        }}
      </Load>
    </LanguageContext>
  );
}

/** Stays in sight on every page, so that nobody takes an invented attack for a real one. */
function DemoLabel() {
  const { t } = useTexts();

  return (
    <p className="demo">
      <strong>DEMO</strong> {t('app.demo')}
    </p>
  );
}

function Panel({ user, theme, path }: { user: SessionUser; theme: Theme; path: string }) {
  const { t } = useTexts();
  const [isOpen, setOpen] = useState(false);
  const mayOpen = (page: Page) => !page.permission || user.permissions.includes(page.permission);
  const [, list, id] = /^(\/incidents|\/pentests)\/(\d+)$/.exec(path) ?? [];
  const page = pages.find((candidate) => candidate.path === (list ?? path));
  const title = t(page?.title ?? 'app.notFound');

  useEffect(() => {
    document.title = `${title} - Secuvara`;
  }, [title]);

  // On a phone, the menu would cover the page it just opened.
  useEffect(() => setOpen(false), [path]);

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
        <Brand />
        <button type="button" className="menu" aria-expanded={isOpen} aria-controls="menu" onClick={() => setOpen(!isOpen)}>
          <Icon name="menu" /> {t('nav.menu')}
        </button>
        <div id="menu" className={isOpen ? 'menu-body open' : 'menu-body'}>
          {menu
            .map((group) => ({ ...group, pages: group.pages.filter(mayOpen) }))
            .filter((group) => group.pages.length > 0)
            .map((group) => (
              <div key={group.title}>
                <p id={group.title}>{t(group.title)}</p>
                <ul aria-labelledby={group.title}>
                  {group.pages.map((candidate) => (
                    <li key={candidate.path}>
                      <PageLink page={candidate} isCurrent={candidate === page} />
                    </li>
                  ))}
                </ul>
              </div>
            ))}
          <div className="menu-end">
            <PageLink page={account} isCurrent={account === page} />
            <button type="button" className="quiet" onClick={() => void signOut()}>
              <Icon name="signOut" /> {t('nav.signOut')}
            </button>
            <OwnAppearance theme={theme} />
          </div>
        </div>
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

function PageLink({ page, isCurrent }: { page: Page; isCurrent: boolean }) {
  const { t } = useTexts();

  return (
    <Link href={page.path} aria-current={isCurrent ? 'page' : undefined}>
      <Icon name={page.icon} /> {t(page.title)}
    </Link>
  );
}

type Preferences = Partial<Pick<SessionUser, 'language' | 'theme'>>;

/** Changes what is given and keeps the rest. If that fails, the panel simply looks as before. */
async function savePreferences(user: SessionUser | null, change: Preferences) {
  if (user) {
    const { language, theme } = { ...user, ...change };
    await send('PUT', '/account/preferences', { language, theme }).catch(() => undefined);
  }
}

/** Switches the language and the theme of the account. */
function OwnAppearance({ theme }: { theme: Theme }) {
  const { user, reload } = useSession();

  async function save(change: Preferences) {
    await savePreferences(user, change);
    await reload();
  }

  return (
    <Appearance
      theme={theme}
      onLanguage={(language) => void save({ language })}
      onTheme={(chosen) => void save({ theme: chosen })}
    />
  );
}

// Before the setup, nobody has chosen a default yet.
function languageOf(session: Session): Language {
  return session.state === 'setupRequired' ? browserLanguage() : session.language;
}

function browserLanguage(): Language {
  return navigator.language.startsWith('tr') ? 'tr' : 'en';
}
