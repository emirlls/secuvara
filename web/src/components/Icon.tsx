const paths = {
  overview: 'M3 3h6v8H3zM11 3h6v5h-6zM11 10h6v7h-6zM3 13h6v4H3z',
  trends: 'M3 3v14h14M6 13l3.5-4 3 2.5L17 6',
  incidents: 'M10 3l7.5 13.5h-15zM10 8v4M10 14.2v.3',
  live: 'M2 10h3.5l2.5-6 4 12 2.5-6H18',
  network: 'M10 7V10M10 10H4.5v3M10 10h5.5v3M7.5 3h5v4h-5zM2.5 13h4v4h-4zM13.5 13h4v4h-4z',
  coverage: 'M2 10c2.4-3.8 5-5.5 8-5.5s5.6 1.7 8 5.5c-2.4 3.8-5 5.5-8 5.5S4.4 13.8 2 10zM10 7.7a2.3 2.3 0 1 0 0 4.6a2.3 2.3 0 1 0 0-4.6z',
  reports: 'M5 2.5h7l3.5 3.5v11.5H5zM12 2.5V6h3.5M7.5 10h5.5M7.5 13.5h5.5',
  pentests: 'M10 3a7 7 0 1 0 0 14a7 7 0 1 0 0-14zM10 7a3 3 0 1 0 0 6a3 3 0 1 0 0-6zM10 1v3M10 16v3M1 10h3M16 10h3',
  attackMap: 'M3 3h4v4H3zM8 3h4v4H8zM13 3h4v4h-4zM3 8h4v4H3zM8 8h4v4H8zM3 13h4v4H3z',
  rules: 'M3 6h6M13 6h4M11 4v4M3 14h2M9 14h8M7 12v4',
  blocks: 'M10 2.5a7.5 7.5 0 1 0 0 15a7.5 7.5 0 1 0 0-15zM4.7 4.7l10.6 10.6',
  threatLists: 'M10 2.5l6.5 2.5v5c0 3.8-2.7 6.4-6.5 7.5c-3.8-1.1-6.5-3.7-6.5-7.5v-5zM7 8h6M7 11h6',
  mail: 'M2.5 4.5h15v11h-15zM2.5 5.5l7.5 5.5 7.5-5.5',
  webhooks: 'M2.5 3.5h15v10h-8l-4 3.5v-3.5h-3zM6.5 7h7M6.5 10h4.5',
  settings: 'M10 7a3 3 0 1 0 0 6a3 3 0 1 0 0-6zM10 2v2.5M10 15.5V18M2 10h2.5M15.5 10H18M4.3 4.3l1.8 1.8M13.9 13.9l1.8 1.8M4.3 15.7l1.8-1.8M13.9 6.1l1.8-1.8',
  users: 'M7.5 4a3 3 0 1 0 0 6a3 3 0 1 0 0-6zM2 16.5c.4-3 2.5-4.5 5.5-4.5s5.1 1.5 5.5 4.5M13 4.5a2.8 2.8 0 0 1 0 5M15 12.5c1.7.6 2.8 2 3 4',
  audit: 'M10 3a7 7 0 1 0 0 14a7 7 0 1 0 0-14zM10 6v4.3l3 1.7',
  account: 'M10 3.5a3.3 3.3 0 1 0 0 6.6a3.3 3.3 0 1 0 0-6.6zM3.5 17c.5-3.3 2.9-5 6.5-5s6 1.7 6.5 5',
  signOut: 'M8 3H3.5v14H8M8 10h9M13.5 6.5L17 10l-3.5 3.5',
  menu: 'M3 5.5h14M3 10h14M3 14.5h14',
  system: 'M2.5 3.5h15v10h-15zM7 17h6M10 13.5V17',
  light: 'M10 6.5a3.5 3.5 0 1 0 0 7a3.5 3.5 0 1 0 0-7zM10 1.5v2M10 16.5v2M1.5 10h2M16.5 10h2M4 4l1.4 1.4M14.6 14.6L16 16M4 16l1.4-1.4M14.6 5.4L16 4',
  dark: 'M16.5 12A7 7 0 0 1 8 3.5a7 7 0 1 0 8.5 8.5z',
} as const;

export type IconName = keyof typeof paths;

/** Only decorates; the text beside it or the name of its button says the same. */
export function Icon({ name }: { name: IconName }) {
  return (
    <svg className="icon" viewBox="0 0 20 20" width="20" height="20" aria-hidden="true">
      <path d={paths[name]} fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round" strokeLinejoin="round" />
    </svg>
  );
}
