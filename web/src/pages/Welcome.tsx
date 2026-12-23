import { type ReactNode, useState } from 'react';
import { ApiError, send } from '../api';
import { Field, Form, useAction } from '../components/Form';
import { CodeField, MfaSetup } from '../components/MfaSetup';
import { useTexts } from '../i18n';

interface WelcomeProps {
  onDone: () => Promise<void>;
}

/** The frame of the pages before the panel opens. */
function Welcome({ title, children }: { title: string; children: ReactNode }) {
  return (
    <main className="welcome">
      <p className="brand">
        <img src="/icon.svg" alt="" width="28" height="28" /> Secuvara
      </p>
      <h1>{title}</h1>
      {children}
    </main>
  );
}

export function SignInPage({ onDone }: WelcomeProps) {
  const { t } = useTexts();
  const action = useAction();
  const [name, setName] = useState('');
  const [password, setPassword] = useState('');
  const [code, setCode] = useState<string>();

  async function signIn() {
    try {
      await send('POST', '/session', { name, password, code: code ?? null });
    } catch (error) {
      if (error instanceof ApiError && error.code === 'codeRequired') {
        setCode('');
        return;
      }

      throw error;
    }

    await onDone();
  }

  return (
    <Welcome title={t('signIn.title')}>
      <Form action={action} submit={t('signIn.submit')} onSubmit={() => void action.run(signIn)}>
        <Field
          label={t('signIn.name')}
          required
          autoFocus
          autoComplete="username"
          value={name}
          onChange={(event) => setName(event.target.value)}
        />
        <Field
          label={t('signIn.password')}
          type="password"
          required
          autoComplete="current-password"
          value={password}
          onChange={(event) => setPassword(event.target.value)}
        />
        {code !== undefined && <CodeField label={t('signIn.code')} value={code} onChange={setCode} />}
      </Form>
      <p className="muted">{t('signIn.help')}</p>
    </Welcome>
  );
}

export function SetupPage({ onDone }: WelcomeProps) {
  const { t } = useTexts();
  const action = useAction();
  const [setupCode, setSetupCode] = useState('');
  const [name, setName] = useState('');
  const [password, setPassword] = useState('');

  return (
    <Welcome title={t('setup.title')}>
      <p>{t('setup.intro')}</p>
      <pre className="command">secuvara user setup-code</pre>
      <Form
        action={action}
        submit={t('setup.submit')}
        onSubmit={() =>
          void action.run(async () => {
            await send('POST', '/setup', { setupCode, name, password });
            await onDone();
          })
        }
      >
        <Field
          label={t('setup.code')}
          required
          autoFocus
          autoComplete="off"
          spellCheck={false}
          value={setupCode}
          onChange={(event) => setSetupCode(event.target.value)}
        />
        <Field
          label={t('signIn.name')}
          required
          autoComplete="username"
          value={name}
          onChange={(event) => setName(event.target.value)}
        />
        <Field
          label={t('signIn.password')}
          hint={t('setup.passwordHint')}
          type="password"
          required
          minLength={12}
          autoComplete="new-password"
          value={password}
          onChange={(event) => setPassword(event.target.value)}
        />
      </Form>
    </Welcome>
  );
}

export function RequiredMfaPage({ onDone }: WelcomeProps) {
  const { t } = useTexts();

  return (
    <Welcome title={t('mfa.title')}>
      <p>{t('mfa.required')}</p>
      <MfaSetup onDone={onDone} />
    </Welcome>
  );
}
