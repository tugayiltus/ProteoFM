import { Button } from '@astryxdesign/core/Button';
import { Grid } from '@astryxdesign/core/Grid';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useCallback, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { MoveDialog } from './MoveDialog';
import { WorkCard, WorkColumn } from './WorkColumn';
import type { WorkFilter } from './workFilter';
import { STAGES, type WorkOrderItem } from './workOrders';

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
  return (
    <VStack gap={3}>
      <Text type="supporting" color="secondary">{t('workBoard.help')}</Text>
      <Grid columns={{ minWidth: COLUMN_WIDTH }} gap={4} align="start">
        {STAGES.filter((stage) => !filter.stage || filter.stage === stage).map((stage) => (
          <WorkColumn
            key={stage}
            name={t(`workStage.${stage}`)}
            filter={{ ...filter, stage }}
            all={address.linkWith({ stage, view: null })}
            renderCard={(item) => (
              <WorkCard key={item.id} item={item}>
                <Button
                  ref={item.id === moved ? keepMoveButton : undefined}
                  size="sm"
                  label={t('workBoard.moveOne', { title: item.title })}
                  onClick={() => {
                    setMoved(item.id);
                    setOpen(item);
                  }}
                >
                  {t('workBoard.move')}
                </Button>
              </WorkCard>
            )}
          />
        ))}
      </Grid>
      {open && <MoveDialog item={open} onClose={() => setOpen(null)} />}
    </VStack>
  );
}
