import { useState } from 'react';
import { encode } from 'uqr';
import { send } from '../api';
import { useTexts } from '../i18n';
import { Field, Form, useAction } from './Form';

export function MfaSetup({ onDone }: { onDone: () => Promise<void> }) {
  const { t } = useTexts();
  const action = useAction();
  const [password, setPassword] = useState('');
  const [setup, setSetup] = useState<{ secret: string; uri: string }>();
  const [code, setCode] = useState('');

  if (!setup) {
    return (
      <Form
        action={action}
        submit={t('mfa.start')}
        onSubmit={() => void action.run(async () => setSetup(await send('POST', '/account/mfa', { password })))}
      >
        <Field
          label={t('mfa.confirmPassword')}
          type="password"
          required
          autoComplete="current-password"
          value={password}
          onChange={(event) => setPassword(event.target.value)}
        />
      </Form>
    );
  }

  return (
    <Form
      action={action}
      submit={t('mfa.submit')}
      onSubmit={() =>
        void action.run(async () => {
          await send('PUT', '/account/mfa', { code });
          await onDone();
        })
      }
    >
      <p>{t('mfa.scan')}</p>
      <QrCode text={setup.uri} label={t('mfa.qr')} />
      <p>
        {t('mfa.secret')} <span className="value secret">{setup.secret.replace(/(.{4})(?=.)/g, '$1 ')}</span>
      </p>
      <CodeField label={t('signIn.code')} value={code} onChange={setCode} />
    </Form>
  );
}

export function CodeField({
  label,
  value,
  onChange,
}: {
  label: string;
  value: string;
  onChange: (value: string) => void;
}) {
  return (
    <Field
      label={label}
      required
      autoFocus
      inputMode="numeric"
      autoComplete="one-time-code"
      maxLength={7}
      value={value}
      onChange={(event) => onChange(event.target.value)}
    />
  );
}

function QrCode({ text, label }: { text: string; label: string }) {
  const { data, size } = encode(text);
  const path = data.flatMap((row, y) => row.map((isDark, x) => (isDark ? `M${x} ${y}h1v1h-1z` : ''))).join('');

  return (
    <svg className="qr" viewBox={`0 0 ${size} ${size}`} role="img" aria-label={label} shapeRendering="crispEdges">
      <path d={path} />
    </svg>
  );
}
