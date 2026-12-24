import { useState } from 'react';
import { type GatewayApproval, type Network, type NetworkDevice, send, useApi } from '../api';
import { ErrorText, Load } from '../components/Feedback';
import { Field, Form, Select, useAction } from '../components/Form';
import { useTexts } from '../i18n';
import { useSession } from '../session';

export function NetworkPage() {
  const { t } = useTexts();
  const { can } = useSession();
  const network = useApi<Network>('/network', 15);
  const mayApprove = can('approveGateways');

  return (
    <>
      <h1>{t('network.title')}</h1>
      <p>{t('network.intro')}</p>
      <Load from={network}>
        {({ devices, approvals }) => {
          const sorted = devices.toSorted(byAddress);
          const gateways = sorted.filter((device) => device.state !== null);
          const hasSeveral = new Set([...devices, ...approvals].map((entry) => entry.sensorId)).size > 1;

          return (
            <>
              <section>
                <h2>{t('network.gateways')}</h2>
                {gateways.length === 0 ? (
                  <p>{t('network.noGateways')}</p>
                ) : (
                  <Gateways gateways={gateways} hasSeveral={hasSeveral} mayApprove={mayApprove} onChanged={network.reload} />
                )}
              </section>
              {approvals.length > 0 && (
                <section>
                  <h2>{t('network.approvals')}</h2>
                  <Approvals
                    approvals={approvals}
                    hasSeveral={hasSeveral}
                    mayApprove={mayApprove}
                    onChanged={network.reload}
                  />
                </section>
              )}
              {mayApprove && gateways.length > 0 && (
                <section>
                  <h2>{t('network.backup')}</h2>
                  <p>{t('network.backupHelp')}</p>
                  <BackupForm gateways={gateways} hasSeveral={hasSeveral} onChanged={network.reload} />
                </section>
              )}
              <section>
                <h2>{t('network.devices')}</h2>
                <Devices devices={sorted.filter((device) => device.state === null)} hasSeveral={hasSeveral} />
              </section>
            </>
          );
        }}
      </Load>
    </>
  );
}

interface ChangeProps {
  /** Whether it has to be said which machine sees something. */
  hasSeveral: boolean;
  mayApprove: boolean;
  onChanged: () => Promise<void>;
}

function Gateways({ gateways, hasSeveral, mayApprove, onChanged }: ChangeProps & { gateways: NetworkDevice[] }) {
  const { t, formatTime } = useTexts();
  const action = useAction();

  function approve({ sensorId, address, mac, state }: NetworkDevice) {
    if (state !== 'unexpected' || window.confirm(t('network.confirmUnexpected', { address, mac }))) {
      void action.run(async () => {
        await send('PUT', '/network/approvals', { sensorId, address, mac });
        await onChanged();
      });
    }
  }

  return (
    <>
      {action.error && <ErrorText error={action.error} />}
      <ul className="rows">
        {gateways.map((gateway) => (
          <li key={`${gateway.sensorId} ${gateway.interface} ${gateway.address}`}>
            <div>
              <h3 className="value">{gateway.address}</h3>
              <p className={gateway.state === 'approved' ? 'good' : 'warning'}>{t(`gateway.${gateway.state!}`)}</p>
              <p className="value">
                {gateway.mac} ({gateway.interface})
              </p>
              {hasSeveral && <p className="value">{t('network.seenBy', { name: gateway.host ?? '-' })}</p>}
              {gateway.changedAt && gateway.previousMac && (
                <p className="muted value">
                  {t('network.changed', { mac: gateway.previousMac, time: formatTime(gateway.changedAt) })}
                </p>
              )}
            </div>
            {mayApprove && gateway.state !== 'approved' && (
              <button
                type="button"
                aria-label={`${t('network.approve')}: ${gateway.address}, ${gateway.mac}${hasSeveral ? `, ${gateway.host}` : ''}`}
                disabled={action.isBusy}
                onClick={() => approve(gateway)}
              >
                {t('network.approve')}
              </button>
            )}
          </li>
        ))}
      </ul>
    </>
  );
}

function Approvals({ approvals, hasSeveral, mayApprove, onChanged }: ChangeProps & { approvals: GatewayApproval[] }) {
  const { t, formatTime } = useTexts();
  const action = useAction();

  function withdraw({ sensorId, address, mac }: GatewayApproval) {
    if (window.confirm(t('network.confirmWithdraw', { address, mac }))) {
      void action.run(async () => {
        await send('DELETE', `/network/approvals/${sensorId}/${address}/${mac}`);
        await onChanged();
      });
    }
  }

  return (
    <>
      {action.error && <ErrorText error={action.error} />}
      <table className="stacking">
        <thead>
          <tr>
            <th>{t('network.address')}</th>
            <th>{t('network.mac')}</th>
            <th>{t('network.approvedBy')}</th>
            {hasSeveral && <th>{t('network.machine')}</th>}
            {mayApprove && <th>{t('network.action')}</th>}
          </tr>
        </thead>
        <tbody>
          {approvals.map((approval) => (
            <tr key={`${approval.sensorId} ${approval.address} ${approval.mac}`}>
              <td className="value">{approval.address}</td>
              <td className="value">{approval.mac}</td>
              <td className="value" data-label={t('network.approvedBy')}>
                {approval.approvedBy}, {formatTime(approval.approvedAt)}
              </td>
              {hasSeveral && (
                <td className="value" data-label={t('network.machine')}>
                  {approval.host ?? t('network.revokedMachine')}
                </td>
              )}
              {mayApprove && (
                <td>
                  <button
                    type="button"
                    aria-label={`${t('network.withdraw')}: ${approval.address}, ${approval.mac}${hasSeveral ? `, ${approval.host ?? '-'}` : ''}`}
                    disabled={action.isBusy}
                    onClick={() => withdraw(approval)}
                  >
                    {t('network.withdraw')}
                  </button>
                </td>
              )}
            </tr>
          ))}
        </tbody>
      </table>
    </>
  );
}

interface BackupProps {
  gateways: NetworkDevice[];
  hasSeveral: boolean;
  onChanged: () => Promise<void>;
}

function BackupForm({ gateways, hasSeveral, onChanged }: BackupProps) {
  const { t } = useTexts();
  const action = useAction();
  const options = new Map(gateways.map((gateway) => [`${gateway.sensorId} ${gateway.address}`, gateway]));
  const [selected, setSelected] = useState('');

  // The chosen one may be gone after the list was loaded again.
  const key = options.has(selected) ? selected : [...options.keys()][0]!;
  const [mac, setMac] = useState('');

  return (
    <Form
      action={action}
      submit={t('network.approveBackup')}
      done={t('app.saved')}
      onSubmit={() =>
        void action.run(async () => {
          const { sensorId, address } = options.get(key)!;
          await send('PUT', '/network/approvals', { sensorId, address, mac: mac.trim() });
          setMac('');
          await onChanged();
        })
      }
    >
      <Select label={t('network.gateway')} value={key} onChange={(event) => setSelected(event.target.value)}>
        {[...options].map(([value, { address, host }]) => (
          <option key={value} value={value}>
            {hasSeveral ? `${address} (${host})` : address}
          </option>
        ))}
      </Select>
      <Field
        label={t('network.mac')}
        hint={t('network.macHint')}
        required
        autoComplete="off"
        spellCheck={false}
        value={mac}
        onChange={(event) => setMac(event.target.value)}
      />
    </Form>
  );
}

function Devices({ devices, hasSeveral }: { devices: NetworkDevice[]; hasSeveral: boolean }) {
  const { t, formatTime } = useTexts();

  if (devices.length === 0) {
    return <p>{t('network.noDevices')}</p>;
  }

  return (
    <table className="stacking">
      <thead>
        <tr>
          <th>{t('network.address')}</th>
          <th>{t('network.mac')}</th>
          <th>{t('network.interface')}</th>
          <th>{t('network.lastChange')}</th>
          <th>{t('network.lastSeen')}</th>
          {hasSeveral && <th>{t('network.machine')}</th>}
        </tr>
      </thead>
      <tbody>
        {devices.map((device) => (
          <tr key={`${device.sensorId} ${device.interface} ${device.address}`}>
            <td className="value">{device.address}</td>
            <td className="value">{device.mac}</td>
            <td className="value" data-label={t('network.interface')}>
              {device.interface}
            </td>
            <td className="value" data-label={t('network.lastChange')}>
              {device.changedAt && device.previousMac
                ? t('network.changed', { mac: device.previousMac, time: formatTime(device.changedAt) })
                : t('network.never')}
            </td>
            <td data-label={t('network.lastSeen')}>{formatTime(device.lastSeenAt)}</td>
            {hasSeveral && (
              <td className="value" data-label={t('network.machine')}>
                {device.host}
              </td>
            )}
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function byAddress(left: NetworkDevice, right: NetworkDevice): number {
  return (
    left.sensorId - right.sensorId ||
    left.interface.localeCompare(right.interface) ||
    left.address.localeCompare(right.address, 'en', { numeric: true })
  );
}
