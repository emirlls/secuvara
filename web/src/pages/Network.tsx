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

          return (
            <>
              <section>
                <h2>{t('network.gateways')}</h2>
                {gateways.length === 0 ? (
                  <p>{t('network.noGateways')}</p>
                ) : (
                  <Gateways gateways={gateways} mayApprove={mayApprove} onChanged={network.reload} />
                )}
              </section>
              {approvals.length > 0 && (
                <section>
                  <h2>{t('network.approvals')}</h2>
                  <Approvals approvals={approvals} mayApprove={mayApprove} onChanged={network.reload} />
                </section>
              )}
              {mayApprove && gateways.length > 0 && (
                <section>
                  <h2>{t('network.backup')}</h2>
                  <p>{t('network.backupHelp')}</p>
                  <BackupForm addresses={[...new Set(gateways.map((g) => g.address))]} onChanged={network.reload} />
                </section>
              )}
              <section>
                <h2>{t('network.devices')}</h2>
                <Devices devices={sorted.filter((device) => device.state === null)} />
              </section>
            </>
          );
        }}
      </Load>
    </>
  );
}

interface ChangeProps {
  mayApprove: boolean;
  onChanged: () => Promise<void>;
}

function Gateways({ gateways, mayApprove, onChanged }: ChangeProps & { gateways: NetworkDevice[] }) {
  const { t, formatTime } = useTexts();
  const action = useAction();

  function approve({ address, mac, state }: NetworkDevice) {
    if (state !== 'unexpected' || window.confirm(t('network.confirmUnexpected', { address, mac }))) {
      void action.run(async () => {
        await send('PUT', '/network/approvals', { address, mac });
        await onChanged();
      });
    }
  }

  return (
    <>
      {action.error && <ErrorText error={action.error} />}
      <ul className="rows">
        {gateways.map((gateway) => (
          <li key={`${gateway.interface} ${gateway.address}`}>
            <div>
              <h3 className="value">{gateway.address}</h3>
              <p className={gateway.state === 'approved' ? 'good' : 'warning'}>{t(`gateway.${gateway.state!}`)}</p>
              <p className="value">
                {gateway.mac} ({gateway.interface})
              </p>
              {gateway.changedAt && gateway.previousMac && (
                <p className="muted value">
                  {t('network.changed', { mac: gateway.previousMac, time: formatTime(gateway.changedAt) })}
                </p>
              )}
            </div>
            {mayApprove && gateway.state !== 'approved' && (
              <button
                type="button"
                aria-label={`${t('network.approve')}: ${gateway.address}, ${gateway.mac}`}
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

function Approvals({ approvals, mayApprove, onChanged }: ChangeProps & { approvals: GatewayApproval[] }) {
  const { t, formatTime } = useTexts();
  const action = useAction();

  function withdraw({ address, mac }: GatewayApproval) {
    if (window.confirm(t('network.confirmWithdraw', { address, mac }))) {
      void action.run(async () => {
        await send('DELETE', `/network/approvals/${address}/${mac}`);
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
            {mayApprove && <th>{t('network.action')}</th>}
          </tr>
        </thead>
        <tbody>
          {approvals.map((approval) => (
            <tr key={`${approval.address} ${approval.mac}`}>
              <td className="value">{approval.address}</td>
              <td className="value">{approval.mac}</td>
              <td className="value" data-label={t('network.approvedBy')}>
                {approval.approvedBy}, {formatTime(approval.approvedAt)}
              </td>
              {mayApprove && (
                <td>
                  <button
                    type="button"
                    aria-label={`${t('network.withdraw')}: ${approval.address}, ${approval.mac}`}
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

function BackupForm({ addresses, onChanged }: { addresses: string[]; onChanged: () => Promise<void> }) {
  const { t } = useTexts();
  const action = useAction();
  const [address, setAddress] = useState(addresses[0]);
  const [mac, setMac] = useState('');

  return (
    <Form
      action={action}
      submit={t('network.approveBackup')}
      done={t('app.saved')}
      onSubmit={() =>
        void action.run(async () => {
          await send('PUT', '/network/approvals', { address, mac: mac.trim() });
          setMac('');
          await onChanged();
        })
      }
    >
      <Select label={t('network.gateway')} value={address} onChange={(event) => setAddress(event.target.value)}>
        {addresses.map((option) => (
          <option key={option}>{option}</option>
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

function Devices({ devices }: { devices: NetworkDevice[] }) {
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
        </tr>
      </thead>
      <tbody>
        {devices.map((device) => (
          <tr key={`${device.interface} ${device.address}`}>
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
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function byAddress(left: NetworkDevice, right: NetworkDevice): number {
  return (
    left.interface.localeCompare(right.interface) || left.address.localeCompare(right.address, 'en', { numeric: true })
  );
}
