import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { useSignedIn } from '../../shell/useSignedIn';
import { BookingDialog } from './BookingDialog';
import type { OpenBooking } from './booking';
import { startAt } from './schedule';
import { usePlannedSites } from './workforce';

/** Work with its person, and its time when it has one. */
export interface PlannedPiece {
  work: OpenBooking['work'];
  assigneeId: string | null;
  booking: Pick<OpenBooking, 'id' | 'version' | 'startsAt' | 'endsAt'> | null;
}

/** Only a board shows the new place of a booking before it is saved. */
const showNothing = () => undefined;

/** Without the right to plan the site of the work there is no button. */
export function AssignAgain({ piece, onOpen }: { piece: PlannedPiece; onOpen: (piece: PlannedPiece) => void }) {
  const { t } = useTranslation();
  const { sites } = usePlannedSites();
  return sites?.some(({ id }) => id === piece.work.facilityId) && (
    <HStack><Button label={t('workforce.assignAgain', { work: piece.work.title })} onClick={() => onOpen(piece)}>{t('rowActions.assignAgain')}</Button></HStack>
  );
}

/** The usual dialog for a person and a time. It stands outside of the list, because the saved work leaves that list. */
export function AssignAgainDialog({ piece: { work, assigneeId, booking }, onDone, onClose }: {
  piece: PlannedPiece; onDone: (text: string) => void; onClose: () => void;
}) {
  const { timeZone: usualZone } = useSignedIn().organization;
  const { sites } = usePlannedSites();
  const timeZone = sites?.find(({ id }) => id === work.facilityId)?.timeZone ?? usualZone;
  const start = booking ? startAt(booking.startsAt, timeZone) : { startsAt: '', instant: null };
  return (
    <BookingDialog
      subject={booking ? { booking: { ...booking, work } } : { item: { work, estimateMinutes: null } }}
      site={work.facilityId}
      timeZone={timeZone}
      target={{ membershipId: assigneeId ?? '', ...start }}
      onPlace={showNothing}
      onDone={onDone}
      onClose={onClose}
    />
  );
}
