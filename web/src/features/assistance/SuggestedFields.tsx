import { Badge, type BadgeProps } from '@astryxdesign/core/Badge';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { oneOf } from '../assets/assets';
import { PRIORITIES, typeName } from '../workCatalog/workCatalog';
import { useFieldNames, useOrigin } from './useFieldNames';
import { useSiteZone } from './useSiteZone';

type Value = components['schemas']['SuggestionValue'];

/** Below this the server asks a person to choose the asset. The page marks every other field in the same way. */
const CERTAIN = 0.8;
const IDENTIFIERS = ['workTypeId', 'categoryId', 'assetId', 'locationId', 'departmentId'];
const TONES: Readonly<Record<Value['by'], BadgeProps['variant']>> = { Source: 'neutral', Machine: 'info', Person: 'success' };

/** Writes a value the way a person reads it. */
function useValueText(zone?: string) {
  const { t } = useTranslation();
  const { timeZone, dateTimeIn } = useDates();
  return ({ name, label }: Value, value: string | null) => {
    if (value === null) {
      return '–';
    }

    const priority = name === 'priority' ? oneOf(PRIORITIES, value) : null;
    if (priority) {
      return t(`priority.${priority}`);
    }

    if (name === 'workTypeId') {
      return typeName(t, { key: label, name: label });
    }

    if (name === 'estimateMinutes') {
      return t('maintenance.duration', { count: Number(value) });
    }

    return name === 'dueAt' ? dateTimeIn(zone ?? timeZone, value) : label ?? value;
  };
}

/** One field: its value, who it comes from, how sure that is and what stood there before. */
export function SuggestedField({ field, zone }: { field: Value; zone?: string }) {
  const { t, i18n } = useTranslation();
  const origin = useOrigin();
  const textOf = useValueText(zone);
  const { value, proposed, by, confidence, isChanged, name, sourceField } = field;
  const percent = new Intl.NumberFormat(i18n.language, { style: 'percent', maximumFractionDigits: 0 });
  const isMachine = by === 'Machine' && value !== null;
  // An identifier of the first proposal has no name any more, so the page only says that there was another one.
  const before = IDENTIFIERS.includes(name) && proposed !== null
    ? t('suggestions.proposedOther')
    : t('suggestions.proposed', { value: textOf(field, proposed) });
  return (
    <VStack gap={1}>
      <Text>{textOf(field, value)}</Text>
      {(value !== null || isChanged) && (
        <HStack gap={2} wrap="wrap" vAlign="center">
          <Badge variant={TONES[by]} label={t(`suggestions.by.${by}`)} />
          {isMachine && confidence < CERTAIN && <Badge variant="warning" label={t('suggestions.unsure')} />}
          <Text type="supporting" color="secondary">
            {[
              by !== 'Person' && origin(sourceField),
              isMachine && t('suggestions.sure', { value: percent.format(confidence) }),
            ].filter(Boolean).join(' · ')}
          </Text>
        </HStack>
      )}
      {isChanged && <Text type="supporting" color="secondary">{before}</Text>}
    </VStack>
  );
}

/** The fields that stand with the fault and not with the work. */
const OF_FAULT = ['symptom', 'categoryId'];

/** The work as it would be made. Its times are those of the site. */
export function SuggestedFields({ fields, facilityId }: { fields: Value[]; facilityId: string }) {
  const zone = useSiteZone(facilityId);
  const names = useFieldNames();
  return (
    <MetadataList label={HALF_FOR_LABELS}>
      {fields.filter(({ name }) => !OF_FAULT.includes(name)).map((field) => (
        <MetadataListItem key={field.name} label={names(field.name)}><SuggestedField field={field} zone={zone} /></MetadataListItem>
      ))}
    </MetadataList>
  );
}
