import { type Blocks, useApi } from '../api';
import { BlockForm, Blocker, EnableHelp, InForce, Unblock } from '../components/Blocking';
import { Load } from '../components/Feedback';
import { SettingsForm } from '../components/SettingsForm';
import { useTexts } from '../i18n';
import { Link } from '../router';
import { useSession } from '../session';

export const isBlockingSetting = (key: string) => key.startsWith('blocking.');

export function BlocksPage() {
  const { t } = useTexts();
  const { can } = useSession();
  const blocks = useApi<Blocks>('/blocks', 5);

  return (
    <>
      <h1>{t('blocks.title')}</h1>
      <p>{t('blocks.intro')}</p>
      <Load from={blocks}>
        {(data) => (
          <>
            {data.isAutomatic && <p>{t('blocks.isAutomatic')}</p>}
            <section>
              {data.blocks.length === 0 ? (
                <p>{t('blocks.none')}</p>
              ) : (
                <BlockTable data={data} onChanged={blocks.reload} />
              )}
            </section>
            <div className="columns">
              {can('blockAddresses') && (
                <section>
                  <h2>{t('blocks.add')}</h2>
                  <BlockForm onChanged={blocks.reload} />
                </section>
              )}
              <Machines data={data} />
            </div>
            {can('manageSettings') && (
              <section>
                <h2>{t('blocks.automatic')}</h2>
                <p>{t('blocks.automaticHelp')}</p>
                <SettingsForm includes={isBlockingSetting} onSaved={blocks.reload} />
              </section>
            )}
          </>
        )}
      </Load>
    </>
  );
}

function BlockTable({ data, onChanged }: { data: Blocks; onChanged: () => Promise<void> }) {
  const { t, formatTime } = useTexts();

  return (
    <table className="stacking">
      <thead>
        <tr>
          <th>{t('blocks.address')}</th>
          <th>{t('blocks.until')}</th>
          <th>{t('blocks.by')}</th>
          <th>{t('blocks.inForce')}</th>
          <th>{t('blocks.action')}</th>
        </tr>
      </thead>
      <tbody>
        {data.blocks.map((block) => (
          <tr key={block.address}>
            <td className="value">
              {block.address}
              {block.incidentId !== null && (
                <div>
                  <Link href={`/incidents/${block.incidentId}`}>{t('blocks.incident', { id: block.incidentId })}</Link>
                </div>
              )}
            </td>
            <td data-label={t('blocks.until')}>{formatTime(block.expiresAt)}</td>
            <td data-label={t('blocks.by')} className="value">
              <Blocker name={block.createdBy} />
            </td>
            <td data-label={t('blocks.inForce')}>
              <InForce block={block} blocks={data} />
            </td>
            <td>
              <Unblock address={block.address} onChanged={onChanged} />
            </td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function Machines({ data }: { data: Blocks }) {
  const { t } = useTexts();

  return (
    <section>
      <h2>{t('blocks.machines')}</h2>
      <ul className="rows">
        {data.machines.map(({ name, sensor, state }) => (
          <li key={name}>
            <span className="value">{name}</span>
            {sensor === 'connected' ? (
              <span className={state === 'working' ? 'good' : state === 'notAllowed' ? 'muted' : 'warning'}>
                {t(`blocking.${state}`)}
              </span>
            ) : (
              <span className="muted">{t(`sensor.${sensor}`)}</span>
            )}
          </li>
        ))}
      </ul>
      <EnableHelp />
    </section>
  );
}
