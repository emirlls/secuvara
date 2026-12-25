import { useState } from 'react';
import { send, type ThreatList, useApi } from '../api';
import { ErrorText, Load } from '../components/Feedback';
import { Field, Form, useAction } from '../components/Form';
import { useTexts } from '../i18n';

const pathOf = (name: string) => `/threat-lists/${encodeURIComponent(name)}`;

export function ThreatListsPage() {
  const { t } = useTexts();
  const lists = useApi<ThreatList[]>('/threat-lists', 30);

  return (
    <>
      <h1>{t('threatLists.title')}</h1>
      <p>{t('threatLists.intro')}</p>
      <Load from={lists}>
        {(rows) => (
          <>
            <section>
              {rows.length === 0 ? <p>{t('threatLists.none')}</p> : <ThreatListTable rows={rows} onChanged={lists.reload} />}
            </section>
            <section>
              <h2>{t('threatLists.add')}</h2>
              <AddThreatList onSaved={lists.reload} />
            </section>
          </>
        )}
      </Load>
    </>
  );
}

function ThreatListTable({ rows, onChanged }: { rows: ThreatList[]; onChanged: () => Promise<void> }) {
  const { t, formatTime } = useTexts();
  const action = useAction();

  function run(method: 'POST' | 'DELETE', path: string) {
    void action.run(async () => {
      await send(method, path);
      await onChanged();
    });
  }

  return (
    <>
      <table className="stacking">
        <thead>
          <tr>
            <th>{t('threatLists.name')}</th>
            <th>{t('threatLists.entries')}</th>
            <th>{t('threatLists.updated')}</th>
            <th>{t('threatLists.action')}</th>
          </tr>
        </thead>
        <tbody>
          {rows.map(({ name, address, entries, updatedAt, failure, failureDetail }) => (
            <tr key={name}>
              <td className="value">
                {name}
                <div className="muted">{address}</div>
              </td>
              <td data-label={t('threatLists.entries')}>{entries}</td>
              <td data-label={t('threatLists.updated')}>
                {updatedAt ? formatTime(updatedAt) : t('threatLists.never')}
                {failure && (
                  <div className="warning">
                    {t(`threatListFailure.${failure}`)}
                    {failureDetail && ` (${failureDetail})`}
                  </div>
                )}
              </td>
              <td>
                <button
                  type="button"
                  aria-label={`${t('threatLists.update')}: ${name}`}
                  disabled={action.isBusy}
                  onClick={() => run('POST', `${pathOf(name)}/update`)}
                >
                  {t('threatLists.update')}
                </button>{' '}
                <button
                  type="button"
                  aria-label={`${t('mail.remove')}: ${name}`}
                  disabled={action.isBusy}
                  onClick={() => {
                    if (window.confirm(t('threatLists.confirmRemove', { name }))) {
                      run('DELETE', pathOf(name));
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
      {action.error && <ErrorText error={action.error} />}
    </>
  );
}

function AddThreatList({ onSaved }: { onSaved: () => Promise<void> }) {
  const { t } = useTexts();
  const action = useAction();
  const [name, setName] = useState('');
  const [address, setAddress] = useState('');

  return (
    <Form
      action={action}
      submit={t('threatLists.save')}
      done={t('threatLists.saved')}
      onSubmit={() =>
        void action.run(async () => {
          await send('PUT', '/threat-lists', { name, address });
          setName('');
          setAddress('');
          await onSaved();
        })
      }
    >
      <Field
        label={t('threatLists.name')}
        hint={t('threatLists.nameHint')}
        required
        maxLength={63}
        autoComplete="off"
        value={name}
        onChange={(event) => setName(event.target.value)}
      />
      <Field
        label={t('threatLists.address')}
        hint={t('threatLists.addressHint')}
        required
        maxLength={2048}
        autoComplete="off"
        spellCheck={false}
        value={address}
        onChange={(event) => setAddress(event.target.value)}
      />
    </Form>
  );
}
