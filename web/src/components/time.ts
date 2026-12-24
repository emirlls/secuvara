/** Turns a time into what a field for local times shows. */
export function toLocalInput(value: string): string {
  const time = new Date(value);
  return new Date(time.getTime() - time.getTimezoneOffset() * 60_000).toISOString().slice(0, 16);
}

/** Turns the local time in a field into one that means the same everywhere. */
export function fromLocalInput(value: string): string {
  return new Date(value).toISOString();
}
