import { useEffect, useState } from 'react';
import { send } from '../api';
import { Field, Form, LanguageOptions, Select, ThemeOptions, useAction } from '../components/Form';
import { MfaSetup } from '../components/MfaSetup';
import { useTexts } from '../i18n';
import { useSession } from '../session';

export function AccountPage() {
  const { t } = useTexts();
  const { user, reload } = useSession();

  return (
    <>
      <h1>{t('account.title')}</h1>
      <p>
        <span className="value">{user.name}</span>, {t(`role.${user.role}`)}
      </p>
      <section>
        <h2>{t('account.preferences')}</h2>
        <Preferences />
      </section>
      <section>
        <h2>{t('account.password')}</h2>
        <ChangePassword />
      </section>
      <section>
        <h2>{t('users.mfa')}</h2>
        <p>{t(user.isMfaEnabled ? 'mfa.on' : 'mfa.off')}</p>
        {user.isMfaEnabled && <p className="muted">{t('mfa.replace')}</p>}
        <MfaSetup key={`${user.isMfaEnabled}`} onDone={reload} />
      </section>
    </>
  );
}

function Preferences() {
  const { t } = useTexts();
  const { user, reload } = useSession();
  const action = useAction();
  const [language, setLanguage] = useState<string>(user.language ?? '');
  const [theme, setTheme] = useState<string>(user.theme ?? '');

  // The menu changes them as well.
  useEffect(() => {
    setLanguage(user.language ?? '');
    setTheme(user.theme ?? '');
  }, [user.language, user.theme]);

  return (
    <Form
      action={action}
      submit={t('app.save')}
      done={t('app.saved')}
      onSubmit={() =>
        void action.run(async () => {
          await send('PUT', '/account/preferences', { language: language || null, theme: theme || null });
          await reload();
        })
      }
    >
      <Select label={t('settings.language')} value={language} onChange={(event) => setLanguage(event.target.value)}>
        <option value="">{t('account.default')}</option>
        <LanguageOptions />
      </Select>
      <Select label={t('settings.theme')} value={theme} onChange={(event) => setTheme(event.target.value)}>
        <option value="">{t('account.default')}</option>
        <ThemeOptions />
      </Select>
    </Form>
  );
}

function ChangePassword() {
  const { t } = useTexts();
  const action = useAction();
  const [currentPassword, setCurrentPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');

  return (
    <Form
      action={action}
      submit={t('account.changePassword')}
      done={t('account.passwordChanged')}
      onSubmit={() =>
        void action.run(async () => {
          await send('PUT', '/account/password', { currentPassword, newPassword });
          setCurrentPassword('');
          setNewPassword('');
        })
      }
    >
      <Field
        label={t('account.currentPassword')}
        type="password"
        required
        autoComplete="current-password"
        value={currentPassword}
        onChange={(event) => setCurrentPassword(event.target.value)}
      />
      <Field
        label={t('account.newPassword')}
        hint={t('setup.passwordHint')}
        type="password"
        required
        minLength={12}
        autoComplete="new-password"
        value={newPassword}
        onChange={(event) => setNewPassword(event.target.value)}
      />
    </Form>
  );
}
