import { Button } from '@astryxdesign/core/Button';
import { Grid } from '@astryxdesign/core/Grid';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useCallback, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { DropZone } from '../workforce/DropZone';
import { MoveDialog } from './MoveDialog';
import { WorkCard, WorkColumn } from './WorkColumn';
import type { WorkFilter } from './workFilter';
import { stageOf, STAGES, type WorkOrderItem, type WorkStage } from './workOrders';

/** The narrowest column, in pixels. On a phone the columns stand below each other. */
export const COLUMN_WIDTH = 230;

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
  const [held, hold] = useState<WorkOrderItem | null>(null);
  const move = (item: WorkOrderItem) => {
    setMoved(item.id);
    setOpen(item);
  };
  /** The steps of the work stand in the same dialog as after the button, so a drag can do nothing that the server would refuse there. */
  const drop = (stage: WorkStage) => () => {
    hold(null);
    if (held && stageOf(held.status) !== stage) {
      move(held);
    }
  };
  return (
    <VStack gap={3}>
      <Text type="supporting" color="secondary">{t('workBoard.help')}</Text>
      <Grid columns={{ minWidth: COLUMN_WIDTH }} gap={4} align="start">
        {STAGES.filter((stage) => !filter.stage || filter.stage === stage).map((stage) => (
          <DropZone key={stage} onDrop={drop(stage)}>
            <WorkColumn
              name={t(`workStage.${stage}`)}
              filter={{ ...filter, stage }}
              all={address.linkWith({ stage, view: null })}
              renderCard={(item) => (
                <WorkCard key={item.id} item={item} onHold={hold}>
                  <Button
                    ref={item.id === moved ? keepMoveButton : undefined}
                    size="sm"
                    label={t('workBoard.moveOne', { title: item.title })}
                    onClick={() => move(item)}
                  >
                    {t('workBoard.move')}
                  </Button>
                </WorkCard>
              )}
            />
          </DropZone>
        ))}
      </Grid>
      {open && <MoveDialog item={open} onClose={() => setOpen(null)} />}
    </VStack>
  );
}
