import type { Definition } from './definition';
import { readSection, type ReadPart } from './readPart';

/** The name of a section, marked with its language. */
export function SectionName({ section, read }: { section: Definition['sections'][number]; read: ReadPart }) {
  const { text, lang } = readSection(section, read);
  return <span lang={lang}>{text}</span>;
}
