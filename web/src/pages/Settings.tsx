import { type Settings, useApi } from '../api';
import { Load } from '../components/Feedback';
import { SettingsForm } from '../components/SettingsForm';
import { useTexts } from '../i18n';
import { isMailSetting } from './Mail';

export function SettingsPage() {
  const { t } = useTexts();
  const settings = useApi<Settings>('/settings');

  return (
    <>
      <h1>{t('settings.title')}</h1>
      <section>
        <h2>{t('settings.general')}</h2>
        <SettingsForm includes={(key) => !isMailSetting(key)} />
      </section>
      <section>
        <h2>{t('settings.startup')}</h2>
        <Load from={settings}>
          {({ startup }) => (
            <>
              <p className="value">
                {startup.address}:{startup.port}
              </p>
              <p>{t(startup.usesHttps ? 'settings.https' : 'settings.http')}</p>
            </>
          )}
        </Load>
        <p className="muted">{t('settings.startupHelp')}</p>
      </section>
    </>
  );
}
