import { useState } from 'react';
import { type BlockedAddress, type Blocks, send } from '../api';
import { useTexts } from '../i18n';
import { useSession } from '../session';
import { ErrorText } from './Feedback';
import { Field, Form, Select, useAction } from './Form';

const durations = [1, 24, 168, 720] as const;

/** Where a block is in force, or why it is nowhere. */
export function InForce({ block, blocks }: { block: BlockedAddress; blocks: Blocks }) {
  const { t } = useTexts();

  return block.machines.length > 0 ? (
    <span className="value">{block.machines.join(', ')}</span>
  ) : (
    <span className="warning">{t(canBlock(blocks) ? 'blocks.pending' : 'blocks.nowhere')}</span>
  );
}

/** The rule that a block was made by without a person, or null. */
function findRule(name: string): string | null {
  return /^rule:(.+)$/.exec(name)?.[1] ?? null;
}

export function Blocker({ name }: { name: string }) {
  const { t } = useTexts();
  const rule = findRule(name);

  return rule ? t('blocks.byRule', { rule }) : name;
}

/** Tells in a sentence who blocked an address, and until when. */
export function BlockedUntil({ block }: { block: BlockedAddress }) {
  const { t, formatTime } = useTexts();
  const rule = findRule(block.createdBy);
  const values = { address: block.address, time: formatTime(block.expiresAt) };

  return rule
    ? t('blocks.blockedByRuleUntil', { rule, ...values })
    : t('blocks.blockedUntil', { name: block.createdBy, ...values });
}

export function canBlock({ machines }: Blocks): boolean {
  return machines.some((machine) => machine.sensor === 'connected' && machine.state === 'working');
}

export function EnableHelp() {
  const { t } = useTexts();

  return (
    <>
      <p>{t('blocks.enableHelp')}</p>
      <pre className="command">secuvara block enable</pre>
    </>
  );
}

interface BlockFormProps {
  /** Given when it is clear which address is meant. */
  address?: string;
  incidentId?: number;
  onChanged: () => Promise<void>;
}

export function BlockForm({ address, incidentId, onChanged }: BlockFormProps) {
  const { t } = useTexts();
  const action = useAction();
  const [entered, setEntered] = useState('');
  const [hours, setHours] = useState(24);
  const target = address ?? entered.trim();

  return (
    <Form
      action={action}
      submit={t('blocks.block')}
      onSubmit={() => {
        if (window.confirm(t('blocks.confirm', { address: target }))) {
          void action.run(async () => {
            await send('POST', '/blocks', { address: target, hours, incidentId: incidentId ?? null });
            setEntered('');
            await onChanged();
          });
        }
      }}
    >
      {address === undefined && (
        <Field
          label={t('blocks.address')}
          hint={t('blocks.addressHint')}
          required
          maxLength={45}
          autoComplete="off"
          spellCheck={false}
          value={entered}
          onChange={(event) => setEntered(event.target.value)}
        />
      )}
      <Select label={t('blocks.duration')} value={hours} onChange={(event) => setHours(Number(event.target.value))}>
        {durations.map((duration) => (
          <option key={duration} value={duration}>
            {t(`blocks.hours${duration}`)}
          </option>
        ))}
      </Select>
    </Form>
  );
}

export function Unblock({ address, onChanged }: { address: string; onChanged: () => Promise<void> }) {
  const { t } = useTexts();
  const { can } = useSession();
  const action = useAction();

  if (!can('blockAddresses')) {
    return null;
  }

  return (
    <>
      <button
        type="button"
        aria-label={`${t('blocks.unblock')}: ${address}`}
        disabled={action.isBusy}
        onClick={() =>
          void action.run(async () => {
            await send('DELETE', `/blocks/${encodeURIComponent(address)}`);
            await onChanged();
          })
        }
      >
        {t('blocks.unblock')}
      </button>
      {action.error && <ErrorText error={action.error} />}
    </>
  );
}
