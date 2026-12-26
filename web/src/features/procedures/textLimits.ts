/** The longest texts that the server takes, in characters. */
export const LONGEST = {
  /** The title of a section, and the label of a field or an option. */
  label: 300,
  /** The code of an item, and the code and the number of a section. */
  itemCode: 50,
  instructions: 4000,
  note: 1000,
  webAddress: 2000,
  unit: 20,
  textAnswer: 4000,
  barcode: 500,
  /** The details of the procedure itself. */
  code: 50,
  title: 200,
  description: 4000,
  subSector: 200,
} as const;

interface TextField { value: string; onChange: (value: string) => void }

/** Stops an input at the longest text that the server takes, as `maxlength` does in a plain input. */
export const limited = <T extends TextField>(field: T, longest: number) => ({ ...field, onChange: (value: string) => field.onChange(value.slice(0, longest)) });
