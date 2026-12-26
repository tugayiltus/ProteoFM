import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { useDates } from '../../shell/useDates';
import { Photos } from '../requests/Photos';

export type AnsweredField = components['schemas']['AnsweredField'];

/** The answers of a sent form under the titles of their sections, in the words of the version with which it was sent. */
export function FormAnswers({ fields }: { fields: readonly AnsweredField[] }) {
  const { t, i18n } = useTranslation();
  const { day } = useDates();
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
  return [...new Set(fields.map(({ section }) => section))].map((section) => (
    <VStack key={section} gap={2}>
      <Text type="label">{section}</Text>
      <MetadataList>
        {fields.filter((field) => field.section === section).map((field) => (
          <MetadataListItem key={field.fieldId} label={field.label}>{show(field)}</MetadataListItem>
        ))}
      </MetadataList>
    </VStack>
  ));
}
