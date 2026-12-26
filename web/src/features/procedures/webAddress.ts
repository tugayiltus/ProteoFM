import type { Definition, Field } from './definition';

const parse = (text: string) => (URL.canParse(text) ? new URL(text) : null);

/** Whether an address may become a link. The server has checked it already, but only a safe one is made into a link. */
export const isWebAddress = (address: string): boolean => parse(address)?.protocol === 'https:';

/**
 * The address as a browser writes it: names of other alphabets as `xn--`, and other letters in percent form. The server takes
 * nothing else. A browser leaves `\` in the query and in the fragment, and the server refuses it, so it is written out too.
 * A text that is no such address stays as it was typed, and the server names the fault.
 */
export const plainAddress = (text: string): string => (isWebAddress(text) ? new URL(text).href.replaceAll('\\', '%5C') : text);

const withPlainAddress = (field: Field): Field => (field.webAddress ? { ...field, webAddress: plainAddress(field.webAddress) } : field);

/** The same draft with every web address in the form that is saved. */
export const withPlainAddresses = (definition: Definition): Definition => (
  { ...definition, sections: definition.sections.map((section) => ({ ...section, fields: section.fields.map(withPlainAddress) })) }
);
