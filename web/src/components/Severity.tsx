import type { Severity as Level } from '../api';
import { useTexts } from '../i18n';

// Every level has its own shape, so that nobody has to tell colours apart.
const shapes: Record<Level, string> = {
  low: 'M8 3a5 5 0 1 0 0 10a5 5 0 1 0 0-10z',
  medium: 'M8 1.5L14.5 8L8 14.5L1.5 8z',
  high: 'M8 1.5L15 14H1z',
  critical: 'M5 1h6l4 4v6l-4 4H5l-4-4V5z',
};

export function Severity({ level }: { level: Level }) {
  const { t } = useTexts();

  return (
    <span className={`severity severity-${level}`}>
      <svg viewBox="0 0 16 16" width="14" height="14" aria-hidden="true">
        <path d={shapes[level]} fill="currentColor" />
      </svg>
      {t(`severity.${level}`)}
    </span>
  );
}
