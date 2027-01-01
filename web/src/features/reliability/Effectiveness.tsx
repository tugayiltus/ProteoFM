import { Banner } from '@astryxdesign/core/Banner';
import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useAmounts } from '../reports/useAmounts';
import { DaysFilter } from './DaysFilter';
import { daysOf } from './days';
import { useEffectiveness } from './production';

const FIGURES = [['availability', 'availability'], ['performance', 'performance'], ['quality', 'quality'], ['overall', 'effectiveness']] as const;
/** The figures are shares, so this is all of what is possible. */
const WHOLE = 1;

/** Availability, performance and quality of some days. When one part is missing no figure is shown, and the part is named instead. */
export function Effectiveness({ assetId, timeZone, address }: {
  assetId: string; timeZone: string; address: ReturnType<typeof useAddressFilter>;
}) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { percent } = useAmounts();
  const { data, error } = useEffectiveness(assetId, daysOf(address));
  const figures = data?.figures;
  const isKnown = figures !== undefined && figures.missing.length === 0;
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('production.effectiveness')}</Heading>
      <Text color="secondary">{t('production.effectivenessHelp')}</Text>
      <HStack gap={3} wrap="wrap"><DaysFilter address={address} /></HStack>
      <ProblemBanner error={error} texts={{ 'validation.failed': t('health.badPeriod') }} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <VStack gap={1}>
          <Text type="supporting" color="secondary">
            {t('intervals.span', { from: dateTimeIn(timeZone, data.from), to: dateTimeIn(timeZone, data.to) })}
          </Text>
          <Text type="supporting" color="secondary">{t('workOrders.dueHelp', { zone: timeZone })}</Text>
        </VStack>
      )}
      {data?.records === 0 && <Text>{t('production.noRecords')}</Text>}
      {data && data.records > 0 && !isKnown && (
        <VStack gap={2}>
          <Text>{t('production.noFigures')}</Text>
          <List listStyle="disc">
            {data.figures.missing.map((part) => <ListItem key={part} label={t(`production.missing${part}`)} />)}
          </List>
        </VStack>
      )}
      {isKnown && (
        <MetadataList label={HALF_FOR_LABELS}>
          {FIGURES.map(([name, key]) => {
            const share = figures[key];
            return <MetadataListItem key={name} label={t(`production.${name}`)}>{share === null ? '–' : percent(share, WHOLE)}</MetadataListItem>;
          })}
        </MetadataList>
      )}
      {isKnown && figures.performance !== null && figures.performance > WHOLE && (
        <Banner status="warning" container="card" title={t('production.tooFast')} />
      )}
    </VStack>
  );
}
