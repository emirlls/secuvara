import { type Settings, useApi } from '../api';
import { Load } from '../components/Feedback';
import { SettingsForm } from '../components/SettingsForm';
import { useTexts } from '../i18n';
import { isBlockingSetting } from './Blocks';
import { isMailSetting } from './Mail';

export function SettingsPage() {
  const { t, formatBytes } = useTexts();
  const settings = useApi<Settings>('/settings');

  return (
    <>
      <h1>{t('settings.title')}</h1>
      <section>
        <h2>{t('settings.general')}</h2>
        <SettingsForm includes={(key) => !isMailSetting(key) && !isBlockingSetting(key)} onSaved={settings.reload} />
      </section>
      <section>
        <h2 id="storage">{t('settings.storage')}</h2>
        <Load from={settings}>
          {({ storage: { usedBytes, limitBytes } }) => (
            <>
              <meter aria-labelledby="storage" value={usedBytes} max={limitBytes} high={limitBytes * 0.9} optimum={0} />
              <p>{t('settings.storageUsed', { used: formatBytes(usedBytes), limit: formatBytes(limitBytes) })}</p>
            </>
          )}
        </Load>
        <p className="muted">{t('settings.storageHelp')}</p>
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
