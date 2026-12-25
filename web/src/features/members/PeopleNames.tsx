import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { PersonItem } from './PeoplePicker';

/** More names would make a row of a table too high. */
const LARGEST = 5;

/** The names of some people in one cell of a table. */
export function PeopleNames({ people }: { people: readonly PersonItem[] }) {
  const { t, i18n } = useTranslation();
  if (people.length === 0) {
    return <Text color="secondary">{t('people.noMembers')}</Text>;
  }

  const names = people.slice(0, LARGEST).map(({ name }) => name);
  const more = people.length - names.length;
  return <Text>{new Intl.ListFormat(i18n.language, { type: 'unit' }).format(more > 0 ? [...names, `+${more}`] : names)}</Text>;
}
