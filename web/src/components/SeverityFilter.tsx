import type { Severity } from '../api';
import { useTexts } from '../i18n';
import { Select } from './Form';

/** Leaves out what is less serious. */
export function SeverityFilter({ value, onChange }: { value: Severity; onChange: (minimum: Severity) => void }) {
  const { t } = useTexts();

  return (
    <Select
      label={t('incidents.minimumSeverity')}
      value={value}
      onChange={(event) => onChange(event.target.value as Severity)}
    >
      {(['low', 'medium', 'high', 'critical'] as const).map((severity) => (
        <option key={severity} value={severity}>
          {t(`severity.${severity}`)}
        </option>
      ))}
    </Select>
  );
}
