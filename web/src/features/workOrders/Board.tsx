import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { Grid } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useCallback, useRef, useState, type RefCallback } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { placeName } from '../assets/assets';
import { useAmounts } from '../reports/useAmounts';
import { MoveDialog } from './MoveDialog';
import { RemainingTime } from './RemainingTime';
import { useWorkOrders, type WorkFilter } from './workFilter';
import { STAGES, STATUS_COLORS, workOrderAddress, type WorkOrderItem, type WorkStage } from './workOrders';

/** The narrowest column, in pixels. On a phone the columns stand below each other. */
const COLUMN_WIDTH = 230;

/** One piece of work with what a person needs to choose the next one. */
function WorkCard({ item, onMove, moveButton }: {
  item: WorkOrderItem; onMove: (item: WorkOrderItem) => void; moveButton: RefCallback<HTMLButtonElement> | undefined;
}) {
  const { t } = useTranslation();
  const { lasting } = useAmounts();
  const { title, number, status, priority, place, asset, assigneeName, queueName, createdByName, estimateMinutes, remainingMinutes } = item;
  const facts = [
    [t('requestCategories.priority'), t(`priority.${priority}`)],
    [t('requests.place'), placeName(place)],
    ...(asset ? [[t('requests.asset'), asset.name]] : []),
    [t('workOrders.responsible'), assigneeName ?? queueName ?? '–'],
    [t('workOrders.enteredBy'), createdByName ?? '–'],
    ...(estimateMinutes === null ? [] : [[t('workOrders.estimate'), lasting(estimateMinutes)]]),
  ];
  return (
    <Card padding={3} role="listitem">
      <VStack gap={2}>
        <VStack gap={0}>
          <Link href={workOrderAddress(item.id)}>{title}</Link>
          <Text type="supporting" color="secondary">{number}</Text>
        </VStack>
        <HStack gap={2} wrap="wrap" vAlign="center">
          <Badge variant={STATUS_COLORS[status]} label={t(`workStatus.${status}`)} />
          <RemainingTime minutes={remainingMinutes} />
        </HStack>
        <VStack gap={0}>
          {facts.map(([name, value]) => <Text key={name} type="supporting">{`${name}: ${value}`}</Text>)}
        </VStack>
        <HStack>
          <Button ref={moveButton} size="sm" label={t('workBoard.moveOne', { title })} onClick={() => onMove(item)}>{t('workBoard.move')}</Button>
        </HStack>
      </VStack>
    </Card>
  );
}

function Column({ stage, address, filter, onMove, moved, moveButton }: {
  stage: WorkStage; address: ReturnType<typeof useAddressFilter>; filter: WorkFilter; onMove: (item: WorkOrderItem) => void;
  moved: string | null; moveButton: RefCallback<HTMLButtonElement>;
}) {
  const { t } = useTranslation();
  const { timeZone } = useDates();
  const { count } = useAmounts();
  const { data, error } = useWorkOrders({ ...filter, stage }, timeZone, 1);
  const name = t(`workStage.${stage}`);
  return (
    <VStack gap={3} role="region" aria-label={name}>
      <HStack gap={2} vAlign="center">
        <Heading level={3} accessibilityLevel={2}>{name}</Heading>
        {data && <Badge label={count(data.total)} />}
      </HStack>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <Text color="secondary">{t('workBoard.none')}</Text>}
      {data && data.items.length > 0 && (
        <VStack gap={3} role="list" aria-label={name}>
          {data.items.map((item) => (
            <WorkCard key={item.id} item={item} onMove={onMove} moveButton={item.id === moved ? moveButton : undefined} />
          ))}
        </VStack>
      )}
      {data && data.total > data.items.length && (
        <Link href={address.linkWith({ stage, view: null })}>{t('workBoard.all', { count: data.total })}</Link>
      )}
    </VStack>
  );
}

/** The work in four steps. A filter for one stage shows only its column. */
export function Board({ address, filter }: { address: ReturnType<typeof useAddressFilter>; filter: WorkFilter }) {
  const { t } = useTranslation();
  const [open, setOpen] = useState<WorkOrderItem | null>(null);
  /** The work that was moved last. Its card can stand in another column afterwards, and still gets the focus back. */
  const [moved, setMoved] = useState<string | null>(null);
  const moveButton = useRef<HTMLButtonElement>(null);
  // The columns are read one by one: the card can stand in the new column before it leaves the old one, and leaving must not take the new button away.
  const keepMoveButton = useCallback((button: HTMLButtonElement | null) => {
    if (button) {
      moveButton.current = button;
    }
  }, []);
  useFocusAfter(open !== null, moveButton);
  return (
    <VStack gap={3}>
      <Text type="supporting" color="secondary">{t('workBoard.help')}</Text>
      <Grid columns={{ minWidth: COLUMN_WIDTH }} gap={4} align="start">
        {STAGES.filter((stage) => !filter.stage || filter.stage === stage).map((stage) => (
          <Column
            key={stage}
            stage={stage}
            address={address}
            filter={filter}
            moved={moved}
            moveButton={keepMoveButton}
            onMove={(item) => {
              setMoved(item.id);
              setOpen(item);
            }}
          />
        ))}
      </Grid>
      {open && <MoveDialog item={open} onClose={() => setOpen(null)} />}
    </VStack>
  );
}
