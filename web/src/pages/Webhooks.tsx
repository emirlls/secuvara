import { useState } from 'react';
import { type DetailLevel, type Severity as Level, send, useApi, type Webhook, type WebhookFailure } from '../api';
import { ErrorText, Load } from '../components/Feedback';
import { Field, Form, LanguageOptions, Select, useAction } from '../components/Form';
import { useTexts } from '../i18n';

const severities: Level[] = ['critical', 'high', 'medium', 'low'];
const kinds: Webhook['kind'][] = ['slack', 'teams', 'discord', 'generic'];

type Values = Pick<Webhook, 'name' | 'kind' | 'language' | 'immediateFrom' | 'detail'>;

const newWebhook = { name: '', kind: 'slack', immediateFrom: 'high', detail: 'technical' } as const;

export function WebhooksPage() {
  const { t, language } = useTexts();
  const webhooks = useApi<Webhook[]>('/webhooks', 10);
  const [edited, setEdited] = useState<Webhook>();

  return (
    <>
      <h1>{t('webhooks.title')}</h1>
      <p>{t('webhooks.intro')}</p>
      <Load from={webhooks}>
        {(rows) => (
          <>
            <section>
              {rows.length === 0 ? (
                <p>{t('webhooks.none')}</p>
              ) : (
                <WebhookTable
                  rows={rows}
                  onEdit={setEdited}
                  onChanged={webhooks.reload}
                  onRemoved={() => setEdited(undefined)}
                />
              )}
            </section>
            <section>
              <h2>{edited ? t('webhooks.change', { name: edited.name }) : t('webhooks.add')}</h2>
              <WebhookForm
                key={edited?.name ?? ''}
                initial={edited ?? { ...newWebhook, language }}
                isNew={!edited}
                onCancel={() => setEdited(undefined)}
                onSaved={webhooks.reload}
              />
            </section>
          </>
        )}
      </Load>
    </>
  );
}

interface WebhookTableProps {
  rows: Webhook[];
  onEdit: (webhook: Webhook) => void;
  onChanged: () => Promise<void>;
  onRemoved: () => void;
}

function WebhookTable({ rows, onEdit, onChanged, onRemoved }: WebhookTableProps) {
  const { t, formatTime } = useTexts();
  const action = useAction();
  const [tested, setTested] = useState<{ name: string; failure: WebhookFailure | null; detail: string | null }>();

  function test(name: string) {
    setTested(undefined);
    void action.run(async () => {
      const result = await send<{ failure: WebhookFailure | null; detail: string | null }>(
        'POST',
        `/webhooks/${encodeURIComponent(name)}/test`,
      );
      setTested({ name, ...result });
      await onChanged();
    });
  }

  function remove(name: string) {
    if (window.confirm(t('webhooks.confirmRemove', { name }))) {
      void action.run(async () => {
        await send('DELETE', `/webhooks/${encodeURIComponent(name)}`);
        setTested(undefined);
        onRemoved();
        await onChanged();
      });
    }
  }

  return (
    <>
      <table className="stacking">
        <thead>
          <tr>
            <th>{t('webhooks.name')}</th>
            <th>{t('webhooks.kind')}</th>
            <th>{t('webhooks.immediate')}</th>
            <th>{t('webhooks.lastSent')}</th>
            <th>{t('webhooks.action')}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((webhook) => (
            <tr key={webhook.name}>
              <td className="value">{webhook.name}</td>
              <td className="value">
                {t(`webhookKind.${webhook.kind}`)}
                <div className="muted">{webhook.host}</div>
              </td>
              <td data-label={t('webhooks.immediate')}>
                <From severity={webhook.immediateFrom} />
              </td>
              <td data-label={t('webhooks.lastSent')}>
                {webhook.lastSentAt ? formatTime(webhook.lastSentAt) : t('webhooks.never')}
                {webhook.failure && (
                  <div className="warning">
                    <Failure code={webhook.failure} detail={webhook.failureDetail} />
                  </div>
                )}
              </td>
              <td>
                <button
                  type="button"
                  aria-label={`${t('webhooks.test')}: ${webhook.name}`}
                  disabled={action.isBusy}
                  onClick={() => test(webhook.name)}
                >
                  {t('webhooks.test')}
                </button>{' '}
                <button type="button" aria-label={`${t('mail.edit')}: ${webhook.name}`} onClick={() => onEdit(webhook)}>
                  {t('mail.edit')}
                </button>{' '}
                <button
                  type="button"
                  aria-label={`${t('mail.remove')}: ${webhook.name}`}
                  disabled={action.isBusy}
                  onClick={() => remove(webhook.name)}
                >
                  {t('mail.remove')}
                </button>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      {action.error && <ErrorText error={action.error} />}
      {tested?.failure && (
        <p className="error" role="alert">
          {tested.name}: <Failure code={tested.failure} detail={tested.detail} />
        </p>
      )}
      <p role="status">{tested && !tested.failure && t('webhooks.testSent', { name: tested.name })}</p>
    </>
  );
}

function From({ severity }: { severity: Level }) {
  const { t } = useTexts();
  const name = t(`severity.${severity}`);
  return severity === 'critical' ? name : t('mail.immediateFrom', { severity: name });
}

function Failure({ code, detail }: { code: WebhookFailure; detail: string | null }) {
  const { t } = useTexts();
  return (
    <>
      {t(`webhookFailure.${code}`)}
      {detail && ` (${detail})`}
    </>
  );
}

interface WebhookFormProps {
  initial: Values;
  isNew: boolean;
  onCancel: () => void;
  onSaved: () => Promise<void>;
}

function WebhookForm({ initial, isNew, onCancel, onSaved }: WebhookFormProps) {
  const { t } = useTexts();
  const action = useAction();
  const [values, setValues] = useState(initial);
  const [address, setAddress] = useState('');
  const change = (changed: Partial<Values>) => setValues({ ...values, ...changed });

  return (
    <Form
      action={action}
      submit={t('webhooks.save')}
      done={t('webhooks.saved')}
      onSubmit={() =>
        void action.run(async () => {
          const { name, kind, language, immediateFrom, detail } = values;
          await send('PUT', '/webhooks', { name, kind, language, immediateFrom, detail, address: address || null });
          setAddress('');
          await onSaved();

          if (isNew) {
            setValues(initial);
          }
        })
      }
    >
      {isNew && (
        <Field
          label={t('webhooks.name')}
          required
          maxLength={63}
          autoComplete="off"
          value={values.name}
          onChange={(event) => change({ name: event.target.value })}
        />
      )}
      <Select
        label={t('webhooks.kind')}
        value={values.kind}
        onChange={(event) => change({ kind: event.target.value as Webhook['kind'] })}
      >
        {kinds.map((kind) => (
          <option key={kind} value={kind}>
            {t(`webhookKind.${kind}`)}
          </option>
        ))}
      </Select>
      <Field
        label={t('webhooks.address')}
        hint={t(isNew ? 'webhooks.addressHint' : 'webhooks.addressKept')}
        type="password"
        required={isNew}
        maxLength={2048}
        autoComplete="off"
        value={address}
        onChange={(event) => setAddress(event.target.value)}
      />
      <Select
        label={t('mail.language')}
        value={values.language}
        onChange={(event) => change({ language: event.target.value as Webhook['language'] })}
      >
        <LanguageOptions />
      </Select>
      <Select
        label={t('webhooks.immediate')}
        value={values.immediateFrom}
        onChange={(event) => change({ immediateFrom: event.target.value as Level })}
      >
        {severities.map((severity) => (
          <option key={severity} value={severity}>
            <From severity={severity} />
          </option>
        ))}
      </Select>
      <Select
        label={t('mail.detail')}
        value={values.detail}
        onChange={(event) => change({ detail: event.target.value as DetailLevel })}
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
