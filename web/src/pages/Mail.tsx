import { useState } from 'react';
import {
  type Mail,
  type MailFailure,
  type MailRow,
  type Recipient,
  type Severity as Level,
  send,
  useApi,
} from '../api';
import { ErrorText, Load } from '../components/Feedback';
import { Field, Form, LanguageOptions, Select, useAction } from '../components/Form';
import { SettingsForm } from '../components/SettingsForm';
import { useTexts } from '../i18n';

const severities: Level[] = ['critical', 'high', 'medium', 'low'];

// Only what cannot wait at once, and everything else once a day.
const newRecipient = { address: '', name: '', immediateFrom: 'critical', digest: 'daily', detail: 'technical' } as const;

/** These settings have their own page. */
export const isMailSetting = (key: string) => key.startsWith('smtp.') || key.startsWith('mail.');

export function MailPage() {
  const { t } = useTexts();
  const mail = useApi<Mail>('/mail', 10);

  return (
    <>
      <h1>{t('mail.title')}</h1>
      <Load from={mail}>
        {(data) => (
          <>
            {!data.isConfigured ? (
              <p className="warning">{t('mail.notConfigured')}</p>
            ) : (
              data.recipients.length === 0 && <p className="warning">{t('mail.noRecipients')}</p>
            )}
            {data.isConfigured && !data.isEncrypted && <p className="warning">{t('mail.unencrypted')}</p>}
            <Recipients recipients={data.recipients} onChanged={mail.reload} />
            <section>
              <h2>{t('mail.server')}</h2>
              <SettingsForm includes={isMailSetting} onSaved={mail.reload} />
            </section>
            <Password isStored={data.hasPassword} onChanged={mail.reload} />
            <Test onDone={mail.reload} />
            <History mails={data.mails} onChanged={mail.reload} />
          </>
        )}
      </Load>
    </>
  );
}

function Recipients({ recipients, onChanged }: { recipients: Recipient[]; onChanged: () => Promise<void> }) {
  const { t, language } = useTexts();
  const action = useAction();
  const [edited, setEdited] = useState<Recipient>();

  return (
    <section>
      <h2>{t('mail.recipients')}</h2>
      {action.error && <ErrorText error={action.error} />}
      {recipients.length > 0 && (
        <table className="stacking">
          <thead>
            <tr>
              <th>{t('mail.address')}</th>
              <th>{t('mail.name')}</th>
              <th>{t('mail.language')}</th>
              <th>{t('mail.immediate')}</th>
              <th>{t('mail.digest')}</th>
              <th>{t('mail.action')}</th>
            </tr>
          </thead>
          <tbody>
            {recipients.map((recipient) => (
              <tr key={recipient.address}>
                <td className="value">{recipient.address}</td>
                <td className="value">{recipient.name}</td>
                <td data-label={t('mail.language')}>{t(`language.${recipient.language}`)}</td>
                <td data-label={t('mail.immediate')}>
                  <Immediate from={recipient.immediateFrom} />
                </td>
                <td data-label={t('mail.digest')}>{t(`digest.${recipient.digest}`)}</td>
                <td>
                  <button
                    type="button"
                    aria-label={`${t('mail.edit')}: ${recipient.address}`}
                    onClick={() => setEdited(recipient)}
                  >
                    {t('mail.edit')}
                  </button>{' '}
                  <button
                    type="button"
                    aria-label={`${t('mail.remove')}: ${recipient.address}`}
                    disabled={action.isBusy}
                    onClick={() => {
                      if (window.confirm(t('mail.confirmRemove', { address: recipient.address }))) {
                        void action.run(async () => {
                          await send('DELETE', `/mail/recipients/${encodeURIComponent(recipient.address)}`);
                          setEdited(undefined);
                          await onChanged();
                        });
                      }
                    }}
                  >
                    {t('mail.remove')}
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <h3>{edited ? t('mail.change', { address: edited.address }) : t('mail.add')}</h3>
      <RecipientForm
        key={edited?.address ?? ''}
        initial={edited ?? { ...newRecipient, language }}
        isNew={!edited}
        onCancel={() => setEdited(undefined)}
        onSaved={onChanged}
      />
    </section>
  );
}

function Immediate({ from }: { from: Level | null }) {
  const { t } = useTexts();

  if (from === null) {
    return t('immediate.never');
  }

  const severity = t(`severity.${from}`);
  return from === 'critical' ? severity : t('mail.immediateFrom', { severity });
}

interface RecipientFormProps {
  initial: Recipient;
  isNew: boolean;
  onCancel: () => void;
  onSaved: () => Promise<void>;
}

function RecipientForm({ initial, isNew, onCancel, onSaved }: RecipientFormProps) {
  const { t } = useTexts();
  const action = useAction();
  const [values, setValues] = useState(initial);
  const change = (changed: Partial<Recipient>) => setValues({ ...values, ...changed });

  return (
    <Form
      action={action}
      submit={t('mail.saveRecipient')}
      done={t('mail.recipientSaved')}
      onSubmit={() =>
        void action.run(async () => {
          await send('PUT', '/mail/recipients', values);
          await onSaved();

          if (isNew) {
            setValues(initial);
          }
        })
      }
    >
      {isNew && (
        <Field
          label={t('mail.address')}
          type="email"
          required
          autoComplete="off"
          value={values.address}
          onChange={(event) => change({ address: event.target.value })}
        />
      )}
      <Field
        label={t('mail.name')}
        maxLength={100}
        autoComplete="off"
        value={values.name}
        onChange={(event) => change({ name: event.target.value })}
      />
      <Select
        label={t('mail.language')}
        value={values.language}
        onChange={(event) => change({ language: event.target.value as Recipient['language'] })}
      >
        <LanguageOptions />
      </Select>
      <Select
        label={t('mail.immediate')}
        value={values.immediateFrom ?? 'never'}
        onChange={(event) =>
          change({ immediateFrom: event.target.value === 'never' ? null : (event.target.value as Level) })
        }
      >
        {severities.map((severity) => (
          <option key={severity} value={severity}>
            <Immediate from={severity} />
          </option>
        ))}
        <option value="never">
          <Immediate from={null} />
        </option>
      </Select>
      <Select
        label={t('mail.digest')}
        value={values.digest}
        onChange={(event) => change({ digest: event.target.value as Recipient['digest'] })}
      >
        {(['never', 'daily', 'weekly'] as const).map((digest) => (
          <option key={digest} value={digest}>
            {t(`digest.${digest}`)}
          </option>
        ))}
      </Select>
      <Select
        label={t('mail.detail')}
        value={values.detail}
        onChange={(event) => change({ detail: event.target.value as Recipient['detail'] })}
      >
        {(['summary', 'technical'] as const).map((detail) => (
          <option key={detail} value={detail}>
            {t(`detail.${detail}`)}
          </option>
        ))}
      </Select>
      {!isNew && (
        <div>
          <button type="button" onClick={onCancel}>
            {t('mail.cancel')}
          </button>
        </div>
      )}
    </Form>
  );
}

function Password({ isStored, onChanged }: { isStored: boolean; onChanged: () => Promise<void> }) {
  const { t } = useTexts();
  const action = useAction();
  const removal = useAction();
  const [password, setPassword] = useState('');

  return (
    <section>
      <h2>{t('mail.password')}</h2>
      <p>{t(isStored ? 'mail.passwordStored' : 'mail.passwordNone')}</p>
      <Form
        action={action}
        submit={t('mail.savePassword')}
        done={t('mail.passwordSaved')}
        onSubmit={() =>
          void action.run(async () => {
            await send('PUT', '/mail/password', { password });
            setPassword('');
            await onChanged();
          })
        }
      >
        <Field
          label={t('mail.newPassword')}
          type="password"
          required
          autoComplete="new-password"
          value={password}
          onChange={(event) => setPassword(event.target.value)}
        />
      </Form>
      {removal.error && <ErrorText error={removal.error} />}
      {isStored && (
        <div>
          <button
            type="button"
            disabled={removal.isBusy}
            onClick={() => {
              if (window.confirm(t('mail.confirmDeletePassword'))) {
                void removal.run(async () => {
                  await send('DELETE', '/mail/password');
                  await onChanged();
                });
              }
            }}
          >
            {t('mail.deletePassword')}
          </button>
        </div>
      )}
    </section>
  );
}

function Test({ onDone }: { onDone: () => Promise<void> }) {
  const { t, language } = useTexts();
  const action = useAction();
  const [address, setAddress] = useState('');
  const [result, setResult] = useState<{ failure: MailFailure | null; detail: string | null }>();

  return (
    <section>
      <h2>{t('mail.test')}</h2>
      <Form
        action={action}
        submit={t('mail.sendTest')}
        done={result && !result.failure ? t('mail.testSent') : undefined}
        onSubmit={() => {
          setResult(undefined);
          void action.run(async () => {
            setResult(await send('POST', `/mail/test?language=${language}`, { address }));
            await onDone();
          });
        }}
      >
        <Field
          label={t('mail.testAddress')}
          type="email"
          required
          autoComplete="off"
          value={address}
          onChange={(event) => setAddress(event.target.value)}
        />
        {result?.failure && (
          <p className="error value" role="alert">
            <Failure code={result.failure} detail={result.detail} />
          </p>
        )}
      </Form>
    </section>
  );
}

function Failure({ code, detail }: { code: MailFailure; detail: string | null }) {
  const { t } = useTexts();
  return (
    <>
      {t(`mailFailure.${code}`)}
      {detail && ` (${detail})`}
    </>
  );
}

function History({ mails, onChanged }: { mails: MailRow[]; onChanged: () => Promise<void> }) {
  const { t, formatTime } = useTexts();
  const action = useAction();

  return (
    <section>
      <h2>{t('mail.history')}</h2>
      {action.error && <ErrorText error={action.error} />}
      {mails.length === 0 ? (
        <p>{t('mail.noMails')}</p>
      ) : (
        <table className="stacking">
          <thead>
            <tr>
              <th>{t('mail.time')}</th>
              <th>{t('mail.subject')}</th>
              <th>{t('mail.recipient')}</th>
              <th>{t('mail.state')}</th>
            </tr>
          </thead>
          <tbody>
            {mails.map((mail) => (
              <tr key={mail.id}>
                <td>{formatTime(mail.createdAtUtc)}</td>
                <td className="value">{mail.subject}</td>
                <td className="value">{mail.recipientAddress}</td>
                <td className="value">
                  {t(`mailState.${mail.state}`)}{' '}
                  {mail.failure && (
                    <>
                      <span className="warning">
                        <Failure code={mail.failure} detail={mail.failureDetail} />
                      </span>{' '}
                      <button
                        type="button"
                        aria-label={`${t('mail.retry')}: ${mail.subject}, ${mail.recipientAddress}`}
                        disabled={action.isBusy}
                        onClick={() =>
                          void action.run(async () => {
                            await send('POST', `/mail/messages/${mail.id}/retry`);
                            await onChanged();
                          })
                        }
                      >
                        {t('mail.retry')}
                      </button>
                    </>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </section>
  );
}
