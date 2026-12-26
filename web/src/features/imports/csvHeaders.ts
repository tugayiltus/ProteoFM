import { ApiError } from '../../api/client';

const QUOTE = '"';
const EMPTY_CHARACTER = '\0';

/** The server takes at most so many columns. A page with a choice for each of more columns would be of no use. */
const MOST_COLUMNS = 256;

/** The same code as the server uses for the same fault, so that both are told in the same words. */
const refuse = (code: string, fields?: Record<string, string[]>) => new ApiError(0, code, fields);

function decode(content: ArrayBuffer): string {
  let text: string;
  try {
    text = new TextDecoder('utf-8', { fatal: true }).decode(content);
  } catch (error) {
    throw new ApiError(0, 'import.encoding', {}, undefined, { cause: error });
  }

  if (text.includes(EMPTY_CHARACTER)) {
    throw refuse('import.encoding');
  }

  return text;
}

/** Cuts the first line at commas or semicolons that do not stand in quotes. */
function cutFirstLine(text: string): string[] {
  const separators = new Set<string>();
  const cells: string[] = [];
  let isQuoted = false;
  let start = 0;
  let at = 0;
  for (; at < text.length; at++) {
    const sign = text.charAt(at);
    if (sign === QUOTE) {
      isQuoted = !isQuoted;
    } else if (!isQuoted && (sign === '\r' || sign === '\n')) {
      break;
    } else if (!isQuoted && (sign === ',' || sign === ';')) {
      separators.add(sign);
      cells.push(text.slice(start, at));
      start = at + 1;
    }
  }

  if (separators.size > 1) {
    throw refuse('import.separator');
  }

  return [...cells, text.slice(start, at)];
}

function readCell(cell: string): string {
  const isInQuotes = cell.length > 1 && cell.startsWith(QUOTE) && cell.endsWith(QUOTE);
  const inner = isInQuotes ? cell.slice(1, -1) : cell;
  // Two quotes stand for one, but only inside of quotes.
  if ((isInQuotes ? inner.replaceAll(QUOTE + QUOTE, '') : inner).includes(QUOTE)) {
    throw refuse('import.format', { 'rows.0': ['invalid'] });
  }

  return inner.replaceAll(QUOTE + QUOTE, QUOTE).trim();
}

/** The headers of a CSV file, read by the rules of the server. The server checks the rows. */
export function readHeaders(content: ArrayBuffer): string[] {
  const text = decode(content);
  if (text.trim() === '') {
    throw refuse('import.empty');
  }

  const cells = cutFirstLine(text);
  if (cells.length > MOST_COLUMNS) {
    throw refuse('import.too_many_columns');
  }

  return cells.map(readCell);
}
