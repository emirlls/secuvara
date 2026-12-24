import type { Coverage, Machine } from './api';

/** The sources that could be read. A machine without a web server has nothing to read for it, which is fine. */
export function expectedSources({ sources }: Machine) {
  return sources.filter((source) => source.state !== 'notConfigured');
}

/** Whether everything that could be read on a machine is read. */
export function isWatched(machine: Machine): boolean {
  const expected = expectedSources(machine);
  return machine.sensor === 'connected' && expected.length > 0 && expected.every((source) => source.state === 'working');
}

export function canSeeEverything({ machines }: Coverage): boolean {
  return machines.every(isWatched);
}
