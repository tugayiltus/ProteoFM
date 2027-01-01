import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDay } from '../../shell/useDates';
import { Photos } from '../requests/Photos';

export type AnsweredField = components['schemas']['AnsweredField'];

/** Before the request is sent the section is known. The server gives only its title. */
type ShownField = AnsweredField & { sectionId?: string };

/** The fields one after the other, in a new group wherever the section changes. */
function bySection(fields: readonly ShownField[]) {
  const groups: { first: ShownField; fields: ShownField[] }[] = [];
  for (const field of fields) {
    const last = groups.at(-1);
    if (last && last.first.section === field.section && last.first.sectionId === field.sectionId) {
      last.fields.push(field);
    } else {
      groups.push({ first: field, fields: [field] });
    }
  }

  return groups;
}

/** The answers of a sent form under the titles of their sections, in the words of the version with which it was sent. */
export function FormAnswers({ fields }: { fields: readonly ShownField[] }) {
  const { t, i18n } = useTranslation();
  const day = useDay();
  const write = (value: number) => new Intl.NumberFormat(i18n.language, { maximumFractionDigits: 20 }).format(value);
  const show = ({ text, number, unit, yes, options, date, latitude, longitude, file }: AnsweredField) => {
    if (file) {
      return <Photos files={[file]} />;
    }

    if (number !== null) {
      return [write(number), unit].filter(Boolean).join(' ');
    }

    if (yes !== null) {
      return t(yes ? 'common.yes' : 'common.no');
    }

    if (latitude !== null && longitude !== null) {
      return `${write(latitude)} / ${write(longitude)}`;
    }

    return date ? day(date) : text ?? options?.join(', ') ?? '–';
  };
  return bySection(fields).map(({ first, fields: answered }) => (
    <VStack key={first.fieldId} gap={2}>
      <Text type="label">{first.section}</Text>
      <MetadataList label={HALF_FOR_LABELS}>
        {answered.map((field) => (
          <MetadataListItem key={field.fieldId} label={field.label}>{show(field)}</MetadataListItem>
        ))}
      </MetadataList>
    </VStack>
  ));
}
