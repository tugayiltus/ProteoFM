import { Badge } from '@astryxdesign/core/Badge';
import { Card } from '@astryxdesign/core/Card';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import type { DragEvent, ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SampleMark } from '../../shell/SampleMark';
import { sampleName } from '../../shell/samples';
import { useDates } from '../../shell/useDates';
import { placeName } from '../assets/assets';
import { useAmounts } from '../reports/useAmounts';
import { RemainingTime } from './RemainingTime';
import { useStatusName } from './useStatusName';
import { useWorkOrders, type WorkFilter } from './workFilter';
import { STATUS_COLORS, workOrderAddress, type WorkOrderItem } from './workOrders';

/** One piece of work with what a person needs to choose the next one. */
export function WorkCard({ item, onHold, children }: {
  item: WorkOrderItem;
  /** Lets the mouse drag the card. It says what the mouse holds, and nothing when it lets go. */
  onHold?: (item: WorkOrderItem | null) => void;
  /** The buttons of the card. */
  children: ReactNode;
}) {
  const { t } = useTranslation();
  const statusName = useStatusName();
  const { lasting } = useAmounts();
  const { title, number, status, priority, place, asset, assigneeName, queueName, createdByName, estimateMinutes, remainingMinutes, isSample } = item;
  const responsible = assigneeName ?? queueName;
  const facts = [
    [t('requestCategories.priority'), t(`priority.${priority}`)],
    ...(responsible ? [[t('workOrders.responsible'), responsible]] : []),
    ...(createdByName ? [[t('workOrders.enteredBy'), createdByName]] : []),
    ...(estimateMinutes === null ? [] : [[t('workOrders.estimate'), lasting(estimateMinutes)]]),
  ];
  const drag = onHold && {
    draggable: true,
    onDragStart: (event: DragEvent<HTMLElement>) => {
      // Firefox starts no drag without data.
      event.dataTransfer.setData('text/plain', number);
      onHold(item);
    },
    onDragEnd: () => onHold(null),
  };
  return (
    <Card padding={3} role="listitem" {...drag}>
      <VStack gap={2}>
        <VStack gap={0}>
          <Link href={workOrderAddress(item.id)}>{title}</Link>
          <Text type="supporting" color="secondary">{number}</Text>
        </VStack>
        <HStack gap={2} wrap="wrap" vAlign="center">
          <Badge variant={STATUS_COLORS[status]} label={statusName(status)} />
          <RemainingTime minutes={remainingMinutes} />
          {isSample && <SampleMark />}
        </HStack>
        <VStack gap={0}>
          <Text type="supporting">{placeName(place)}</Text>
          {asset && <Text type="supporting">{sampleName(t, asset)}</Text>}
          {facts.map(([name, value]) => <Text key={name} type="supporting">{`${name}: ${value}`}</Text>)}
        </VStack>
        <HStack gap={2} wrap="wrap">{children}</HStack>
      </VStack>
    </Card>
  );
}

/** The first page of the work that a filter finds, with a link to all of it. */
export function WorkColumn({ name, filter, all, renderCard }: {
  name: string; filter: WorkFilter;
  /** The address of the list with the same work. */
  all: string; renderCard: (item: WorkOrderItem) => ReactNode;
}) {
  const { t } = useTranslation();
  const { timeZone } = useDates();
  const { count } = useAmounts();
  const { data, error } = useWorkOrders(filter, timeZone, 1);
  return (
    <VStack gap={3} role="region" aria-label={name}>
      <HStack gap={2} vAlign="center">
        <Heading level={3} accessibilityLevel={2}>{name}</Heading>
        {data && <Badge label={count(data.total)} />}
      </HStack>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <Text color="secondary">{t('workBoard.none')}</Text>}
      {data && data.items.length > 0 && <VStack gap={3} role="list" aria-label={name}>{data.items.map(renderCard)}</VStack>}
      {data && data.total > data.items.length && <Link href={all}>{t('workBoard.all', { count: data.total })}</Link>}
    </VStack>
  );
}
