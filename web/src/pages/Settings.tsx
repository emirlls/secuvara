import { useState } from 'react';
import { ApiError, type Settings, send, useApi } from '../api';
import { Load } from '../components/Feedback';
import { Field, Form, LanguageOptions, Select, ThemeOptions, useAction } from '../components/Form';
import { isTextKey, useTexts } from '../i18n';
import { useSession } from '../session';

export function SettingsPage() {
  const { t } = useTexts();
  const settings = useApi<Settings>('/settings');
  const [hasConflict, setConflict] = useState(false);

  return (
    <>
      <h1>{t('settings.title')}</h1>
      {hasConflict && (
        <p className="warning" role="alert">
          {t('settings.conflict')}
        </p>
      )}
      <Load from={settings}>
        {(data) => (
          <>
            <section>
              <h2>{t('settings.general')}</h2>
              <SettingsForm
                key={data.version}
                settings={data}
                onSaved={settings.reload}
                onConflict={async () => {
                  setConflict(true);
                  await settings.reload();
                }}
                onStart={() => setConflict(false)}
              />
            </section>
            <section>
              <h2>{t('settings.startup')}</h2>
              <p className="value">
                {data.startup.address}:{data.startup.port}
              </p>
              <p>{t(data.startup.usesHttps ? 'settings.https' : 'settings.http')}</p>
              <p className="muted">{t('settings.startupHelp')}</p>
            </section>
          </>
        )}
      </Load>
    </>
  );
}

interface SettingsFormProps {
  settings: Settings;
  onStart: () => void;
  onSaved: () => Promise<void>;
  onConflict: () => Promise<void>;
}

function SettingsForm({ settings, onStart, onSaved, onConflict }: SettingsFormProps) {
  const { t } = useTexts();
  const { reload: reloadSession } = useSession();
  const action = useAction();
  const [values, setValues] = useState(() => Object.fromEntries(settings.settings.map((s) => [s.key, s.value])));

  async function save() {
    onStart();

    try {
      await send('PUT', '/settings', { version: settings.version, values });
    } catch (error) {
      if (error instanceof ApiError && error.code === 'conflict') {
        return onConflict();
      }

      throw error;
    }

    await reloadSession();
    await onSaved();
  }

  return (
    <Form action={action} submit={t('app.save')} onSubmit={() => void action.run(save)}>
      {settings.settings.map(({ key, allowed }) => {
        const textKey = `settings.${key}`;
        const label = isTextKey(textKey) ? t(textKey) : key;
        const range = /^(\d+)-(\d+)$/.exec(allowed);
        const change = (value: string) => setValues({ ...values, [key]: value });

        if (key === 'web.trustedProxies') {
          return (
            <Field
              key={key}
              label={label}
              hint={t('settings.trustedProxiesHelp', { example: allowed })}
              autoComplete="off"
              spellCheck={false}
              value={values[key]}
              onChange={(event) => change(event.target.value)}
            />
          );
        }

        return range ? (
          <Field
            key={key}
            label={label}
            hint={t('settings.range', { range: allowed })}
            type="number"
            required
            min={range[1]}
            max={range[2]}
            value={values[key]}
            onChange={(event) => change(event.target.value)}
          />
        ) : (
          <Select key={key} label={label} value={values[key]} onChange={(event) => change(event.target.value)}>
            {key === 'language' ? <LanguageOptions /> : <ThemeOptions />}
          </Select>
        );
      })}
    </Form>
  );
}
