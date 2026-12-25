/**
 * Changes a number between the way it is stored, with a point, and the way the language writes it.
 * Point and comma change places, so a thousands separator never becomes a decimal sign. The server refuses it.
 */
export function swapSeparators(text: string, language: string): string {
  const usesComma = new Intl.NumberFormat(language).formatToParts(1.5).some(({ type, value }) => type === 'decimal' && value === ',');
  return usesComma ? text.replace(/[.,]/g, (sign) => (sign === ',' ? '.' : ',')) : text;
}
