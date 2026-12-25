import { useTexts } from '../i18n';

const periods = [7, 30, 90];

interface PeriodSwitchProps {
  days: number;
  onChange: (days: number) => void;
}

export function PeriodSwitch({ days, onChange }: PeriodSwitchProps) {
  const { t } = useTexts();

  return (
    <div className="switch" role="group" aria-label={t('trends.period')}>
      {periods.map((count) => (
        <button key={count} type="button" aria-pressed={count === days} onClick={() => onChange(count)}>
          {t('trends.days', { count })}
        </button>
      ))}
    </div>
  );
}
