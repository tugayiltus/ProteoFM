/** A header of the file with what a person or the header itself says about it. */
export interface Column {
  header: string;
  /** The places in the file, counted from 1. A header can stand there more than once. */
  numbers: number[];
  /** Null leaves the column out. Undefined means that nobody has decided yet. */
  field: string | null | undefined;
  /** The code of the server for this column. */
  error: string | undefined;
}

export type Choices = ReadonlyMap<string, string | null>;
export type ColumnErrors = Readonly<Record<string, readonly string[]>>;

const errorName = (number: number) => `columns.${number}`;
const DUPLICATE = 'import.column_duplicate';
const MISSING_PREFIX = 'fields.';

/** A header that is the name of a field stands for it, as on the server. Every other one waits for a choice. */
export function columnsOf(headers: readonly string[], fields: readonly string[], choices: Choices, errors: ColumnErrors): Column[] {
  const places = new Map<string, number[]>();
  headers.forEach((header, index) => places.set(header, [...places.get(header) ?? [], index + 1]));
  return [...places]
    .map(([header, numbers]): Column => ({
      header,
      numbers,
      field: choices.has(header) ? choices.get(header) : fields.find((field) => field.toLowerCase() === header.toLowerCase()),
      error: numbers.map((number) => errors[errorName(number)]?.[0]).find((code) => code !== undefined),
    }))
    // Spreadsheets add empty columns, and the server ignores them. It names those that hold values.
    .filter(({ header, error }) => header !== '' || choices.has('') || error !== undefined);
}

/** The errors that can still be true after a column has got another field. */
export function errorsAfter(errors: ColumnErrors, { numbers }: Column): ColumnErrors {
  const settled = new Set(numbers.map(errorName));
  return Object.fromEntries(Object.entries(errors).filter(([name, codes]) => !settled.has(name) && codes[0] !== DUPLICATE));
}

/** The fields that the server has missed and that still have no column. */
export function missingFields(errors: ColumnErrors, columns: readonly Column[]): string[] {
  const chosen = new Set(columns.map(({ field }) => field));
  return Object.keys(errors)
    .filter((name) => name.startsWith(MISSING_PREFIX))
    .map((name) => name.slice(MISSING_PREFIX.length))
    .filter((field) => !chosen.has(field));
}
