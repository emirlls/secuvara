/** Returns a round number that is not below the value, as the upper end of an axis. */
export function roundUp(value: number): number {
  if (value <= 5) {
    return Math.max(1, Math.ceil(value));
  }

  const magnitude = 10 ** Math.floor(Math.log10(value));
  return [1, 2, 5, 10].map((step) => step * magnitude).find((candidate) => candidate >= value)!;
}

/** Returns the numbers to write on an axis. Only whole numbers can be counted. */
export function axisOf(top: number): number[] {
  return top % 2 === 0 ? [top, top / 2, 0] : [top, 0];
}
