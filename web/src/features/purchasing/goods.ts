import { refused } from '../parts/useNumbers';

/** Quantities have few decimals. Below this, a difference comes only from the way a computer counts. */
const SAME = 1e-6;

/** What is left of a quantity, without the traces of counting with fractions. */
export const restOf = (whole: number, taken: number) => Number((whole - taken).toFixed(6));

export const quantityOf = (line: string) => `${line}.quantity`;

/**
 * The lines with a quantity. Nothing is sent when there is none, or when a line has more than what is left: the person reads it
 * beside the field. The server checks it again, because somebody else can have booked in the meantime.
 */
export function chosenLines<T extends { name: string; rest: number }>(lines: readonly T[], values: Record<string, string>, tooMuch: string) {
  const [first] = lines;
  const chosen = lines.filter(({ name }) => values[quantityOf(name)]).map((line) => ({ ...line, quantity: Number(values[quantityOf(line.name)]) }));
  if (first && chosen.length === 0) {
    throw refused({ [quantityOf(first.name)]: ['required'] });
  }

  const wrong = chosen.filter(({ quantity, rest }) => quantity - rest > SAME);
  if (wrong.length > 0) {
    throw refused(Object.fromEntries(wrong.map(({ name }) => [quantityOf(name), [tooMuch]])));
  }

  return chosen;
}
