import { Badge, type BadgeProps } from '@astryxdesign/core/Badge';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { SampleMark } from '../../shell/SampleMark';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { placeName } from '../assets/assets';
import { visitAddress, type VisitItem, type VisitState } from './fieldService';
import { useMeasures } from './useMeasures';

const WRITTEN = { whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' } as const;

const VISIT_COLORS: Record<VisitState, NonNullable<BadgeProps['variant']>> = {
  Planned: 'info', Arrived: 'warning', Finished: 'success', Cancelled: 'neutral', Closed: 'neutral',
};

export function VisitBadge({ state }: { state: VisitState }) {
  const { t } = useTranslation();
  return <Badge variant={VISIT_COLORS[state]} label={t(`fieldService.visitState.${state}`)} />;
}

/** Visits below each other. The point of the fault stands here, never the place of a person. */
export function VisitList({ label, visits, timeZone, address }: {
  label: string;
  visits: readonly VisitItem[];
  /** The time zone of the site, for visits whose work the person cannot see. */
  timeZone?: string;
  address: ReturnType<typeof useAddressFilter>;
}) {
  const { t } = useTranslation();
  const { dateTimeIn, timeZone: ownZone } = useDates();
  const { point } = useMeasures();
  return (
    <List hasDividers aria-label={label}>
      {visits.map(({ id, work: seen, personName, plannedStartAt, plannedEndAt, state }) => {
        const zone = seen?.work.timeZone ?? timeZone ?? ownZone;
        return (
          <ListItem
            key={id}
            href={address.carryTo(visitAddress(id), {})}
            label={seen?.work.title ?? t('fieldService.hiddenWork')}
            description={(
              <VStack gap={1}>
                <HStack gap={2} wrap="wrap" vAlign="center">
                  <VisitBadge state={state} />
                  {seen?.work.isSample && <SampleMark />}
                  {seen && <Text color="secondary">{seen.work.number}</Text>}
                  {personName && <Text color="secondary">{personName}</Text>}
                </HStack>
                <Text color="secondary">{t('workforce.fromTo', { from: dateTimeIn(zone, plannedStartAt), to: dateTimeIn(zone, plannedEndAt) })}</Text>
                {seen && <Text color="secondary">{placeName(seen.work.place)}</Text>}
                {seen?.placeNote && <Text color="secondary" style={WRITTEN}>{seen.placeNote}</Text>}
                {seen?.point && <Text color="secondary">{t('fieldService.faultAt', { point: point(seen.point) })}</Text>}
              </VStack>
            )}
          />
        );
      })}
    </List>
  );
}
