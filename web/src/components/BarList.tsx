import type { ReactNode } from 'react';

interface BarListProps {
  items: { name: string; count: number }[];
  /** Shows something else than the plain name, such as a link. */
  render?: (name: string) => ReactNode;
}

/** A ranking. The numbers are written out, so the bars only help to compare. */
export function BarList({ items, render }: BarListProps) {
  const top = Math.max(...items.map((item) => item.count));

  return (
    <ol className="bars">
      {items.map(({ name, count }) => (
        <li key={name}>
          <span className="value">{render ? render(name) : name}</span>
          <strong>{count}</strong>
          <span className="bar" aria-hidden="true">
            <span className="tone-outside" style={{ width: `${(count / top) * 100}%` }} />
          </span>
        </li>
      ))}
    </ol>
  );
}
