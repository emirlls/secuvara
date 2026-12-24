import type { ReactNode } from 'react';

export function Tiles({ children }: { children: ReactNode }) {
  return <dl className="tiles">{children}</dl>;
}

interface TileProps {
  name: string;
  value: string | number;
  note?: string;
  /** Marks a number that somebody should look at. */
  isAlarming?: boolean;
}

export function Tile({ name, value, note, isAlarming }: TileProps) {
  return (
    <div className={isAlarming ? 'tile alarming' : 'tile'}>
      <dt>{name}</dt>
      <dd className="tile-value">{value}</dd>
      {note && <dd className="muted">{note}</dd>}
    </div>
  );
}
