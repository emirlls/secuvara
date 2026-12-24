import type { Stage, StageCounts } from '../api';
import { useTexts } from '../i18n';

const outside = ['reconnaissance', 'accessAttempt'] as const;
const inside = ['access', 'persistence', 'impact'] as const;

export function isInside(stage: Stage): boolean {
  return inside.some((step) => step === stage);
}

/** Shows on which side of the wall the attacks ended: before it, or behind it. */
export function Perimeter({ stages }: { stages: StageCounts }) {
  const { t } = useTexts();
  const top = Math.max(1, ...[...outside, ...inside].map((stage) => stages[stage]));
  const count = inside.reduce((sum, stage) => sum + stages[stage], 0);

  return (
    <>
      <p className={count > 0 ? 'error' : undefined}>
        {t(count > 0 ? 'perimeter.inside' : 'perimeter.outside', { count })}
      </p>
      <div className="perimeter">
        <Side name={t('perimeter.before')} tone="outside" steps={outside} stages={stages} top={top} />
        <Side name={t('perimeter.behind')} tone="inside" steps={inside} stages={stages} top={top} />
      </div>
      {count > 0 && <p className="muted">{t('perimeter.help')}</p>}
    </>
  );
}

interface SideProps {
  name: string;
  tone: 'outside' | 'inside';
  steps: readonly Stage[];
  stages: StageCounts;
  top: number;
}

function Side({ name, tone, steps, stages, top }: SideProps) {
  const { t } = useTexts();

  return (
    <div className={`side side-${tone}`}>
      <h3>{name}</h3>
      <ol>
        {steps.map((stage) => (
          <li key={stage}>
            <span className="step-track" aria-hidden="true">
              <span className={`tone-${tone}`} style={{ height: `${(stages[stage] / top) * 100}%` }} />
            </span>
            <strong>{stages[stage]}</strong>
            <span>{t(`stage.${stage}`)}</span>
          </li>
        ))}
      </ol>
    </div>
  );
}
