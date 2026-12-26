import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import type { OpenBooking } from './booking';
import { useScheduleChanges } from './useScheduleChanges';
import { useRefreshWorkforce } from './workforce';

/** Takes work out of the schedule. It goes back to the open work and keeps its state. */
export function ReleaseDialog({ booking, onDone, onClose }: { booking: OpenBooking; onDone: (text: string) => void; onClose: () => void }) {
  const { t } = useTranslation();
  const { release } = useScheduleChanges();
  const refresh = useRefreshWorkforce();
  const [{ id, version, work }] = useState(booking);
  const take = useMutation({
    mutationFn: async () => {
      await release(id, { version });
      onDone(t('schedule.released', { work: work.title }));
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('schedule.release')}
      subtitle={`${work.number} · ${work.title}`}
      error={take.error}
      isUnsaved={false}
      isSaving={take.isPending}
      saveLabel={t('schedule.release')}
      onSave={() => take.mutate()}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={take.error} />
      <Text>{t('schedule.releaseHelp')}</Text>
    </EditDialog>
  );
}
