import { useState } from 'react';
import { ApiError, type Settings, send, useApi } from '../api';
import { isTextKey, useTexts } from '../i18n';
import { useSession } from '../session';
import { Load } from './Feedback';
import { Field, Form, LanguageOptions, Select, TextArea, ThemeOptions, useAction } from './Form';

interface SettingsFormProps {
  /** Chooses the settings that belong to this form. */
  includes: (key: string) => boolean;
  onSaved?: () => Promise<void>;
}

/** Shows some of the settings and keeps people from overwriting each other's changes. */
export function SettingsForm({ includes, onSaved }: SettingsFormProps) {
  const { t } = useTexts();
  const settings = useApi<Settings>('/settings');
  const [hasConflict, setConflict] = useState(false);

  return (
    <>
      {hasConflict && (
        <p className="warning" role="alert">
          {t('settings.conflict')}
        </p>
      )}
      <Load from={settings}>
        {(data) => (
          <Values
            key={data.version}
            version={data.version}
            settings={data.settings.filter(({ key }) => includes(key))}
            onStart={() => setConflict(false)}
            onSaved={async () => {
              await settings.reload();
              await onSaved?.();
            }}
            onConflict={async () => {
              setConflict(true);
              await settings.reload();
            }}
          />
        )}
      </Load>
    </>
  );
}

interface ValuesProps {
  version: number;
  settings: Settings['settings'];
  onStart: () => void;
  onSaved: () => Promise<void>;
  onConflict: () => Promise<void>;
}

function Values({ version, settings, onStart, onSaved, onConflict }: ValuesProps) {
  const { reload: reloadSession } = useSession();
  const { t } = useTexts();
  const action = useAction();
  const [values, setValues] = useState(() => Object.fromEntries(settings.map((s) => [s.key, s.value])));

  async function save() {
    onStart();

    try {
      await send('PUT', '/settings', { version, values });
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
      {settings.map(({ key, allowed }) => (
        <Setting
          key={key}
          name={key}
          allowed={allowed}
          value={values[key] ?? ''}
          onChange={(value) => setValues({ ...values, [key]: value })}
        />
      ))}
    </Form>
  );
}

interface SettingProps {
  name: string;
  allowed: string;
  value: string;
  onChange: (value: string) => void;
}

function Setting({ name, allowed, value, onChange }: SettingProps) {
  const { t } = useTexts();
  const textKey = `settings.${name}`;
  const label = isTextKey(textKey) ? t(textKey) : name;
  const range = /^(\d+)-(\d+)$/.exec(allowed);
  const field = { label, value, onChange: (event: { target: { value: string } }) => onChange(event.target.value) };

  if (range) {
    return <Field {...field} hint={rangeHint()} type="number" required min={range[1]} max={range[2]} />;
  }

  switch (name) {
    case 'language':
      return (
        <Select {...field}>
          <LanguageOptions />
        </Select>
      );
    case 'theme':
      return (
        <Select {...field}>
          <ThemeOptions />
        </Select>
      );
    case 'smtp.security':
      return (
        <Select {...field}>
          {(['starttls', 'tls', 'none'] as const).map((security) => (
            <option key={security} value={security}>
              {t(`security.${security}`)}
            </option>
          ))}
        </Select>
      );
    case 'updates.check':
      return (
        <Select {...field}>
          {(['off', 'on'] as const).map((state) => (
            <option key={state} value={state}>
              {t(`updates.${state}`)}
            </option>
          ))}
        </Select>
      );
    case 'blocking.automatic':
      return (
        <Select {...field}>
          {(['off', 'on'] as const).map((state) => (
            <option key={state} value={state}>
              {t(`blocking.automatic.${state}`)}
            </option>
          ))}
        </Select>
      );
    case 'smtp.certificateAuthority':
      return <TextArea {...field} hint={t('settings.certificateHelp', { example: allowed })} rows={3} spellCheck={false} />;
    case 'smtp.user':
      return <Field {...field} hint={t('settings.smtpUserHelp')} autoComplete="off" spellCheck={false} />;
    case 'web.trustedProxies':
      return (
        <Field
          {...field}
          hint={t('settings.trustedProxiesHelp', { example: allowed })}
          autoComplete="off"
          spellCheck={false}
        />
      );
    default:
      return (
        <Field {...field} hint={t('settings.example', { example: allowed })} autoComplete="off" spellCheck={false} />
      );
  }

  function rangeHint() {
    switch (name) {
      case 'mail.hourlyLimit':
        return t('settings.hourlyLimitHelp', { range: allowed });
      case 'mail.digestHour':
        return t('settings.digestHourHelp', { range: allowed });
      default:
        return t('settings.range', { range: allowed });
    }
  }
}
