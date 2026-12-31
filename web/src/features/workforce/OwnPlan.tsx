import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useDates } from '../../shell/useDates';
import { clockTime } from '../../shell/zonedTime';
import { timeOf } from '../workOrders/repetition';
import { overlaps } from './schedule';
import { nameOfWeekday } from './weekdays';
import {
  LEAVE_ADDRESS, useAllPeopleOfSite, useAllShifts, useQualifications, useWaitingLeave, type OutsideConflict, type PlannedSite,
} from './workforce';

type Props = { entry: OutsideConflict; site: PlannedSite & { timeZone: string } };

const DAY_LENGTH = 'YYYY-MM-DD'.length;

/** What was found, or why nothing stands here. It can have changed since the entry came, or belong to another site. */
function Found({ lines, error }: { lines: readonly { key: string; text: string }[] | undefined; error: Error | null }) {
  const { t } = useTranslation();
  if (!lines) {
    return error ? <ProblemBanner error={error} /> : <Text color="secondary">{t('common.loading')}</Text>;
  }

  return (
    <VStack gap={1}>
      {lines.length === 0 && <Text color="secondary">{t('workforce.outside.notHere')}</Text>}
      {lines.map(({ key, text }) => <Text key={key}>{text}</Text>)}
    </VStack>
  );
}

function Absences({ entry: { membershipId, startsAt, endsAt }, site }: Props) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { data, error } = useAllPeopleOfSite(site.id);
  const absences = startsAt && endsAt
    ? data?.find(({ id }) => id === membershipId)?.absences.filter((absence) => !absence.isOutside && overlaps(absence, { startsAt, endsAt }))
    : [];
  const lines = data && (absences ?? []).map((absence) => ({
    key: absence.id,
    text: t('schedule.away', { from: dateTimeIn(site.timeZone, absence.startsAt), to: dateTimeIn(site.timeZone, absence.endsAt) }),
  }));
  return <Found lines={lines} error={error} />;
}

function Requests({ entry: { membershipId, startsAt, endsAt }, site }: Props) {
  const { t } = useTranslation();
  const { day } = useDates();
  const { data, error } = useWaitingLeave(site.id);
  const dayOf = (instant: string) => clockTime(instant, site.timeZone).slice(0, DAY_LENGTH);
  const lines = data
    ?.filter((leave) => leave.membershipId === membershipId && startsAt && endsAt && leave.firstDay <= dayOf(endsAt) && dayOf(startsAt) <= leave.lastDay)
    .map(({ id, firstDay, lastDay }) => ({ key: id, text: t('workforce.fromTo', { from: day(firstDay), to: day(lastDay) }) }));
  return (
    <VStack gap={1}>
      <Found lines={lines} error={error} />
      <HStack><Link href={`${LEAVE_ADDRESS}&site=${site.id}`}>{t('workforce.outside.toLeave')}</Link></HStack>
    </VStack>
  );
}

function Shifts({ entry: { membershipId }, site }: Props) {
  const { t, i18n } = useTranslation();
  const { data, error } = useAllShifts(site.id);
  const lines = data
    ?.filter(({ isActive, members }) => isActive && members.some(({ id }) => id === membershipId))
    .map(({ id, name, startMinute, endMinute, weekdays }) => ({
      key: id,
      text: t('workforce.outside.shift', {
        shift: name,
        hours: t('workforce.fromTo', { from: timeOf(startMinute), to: timeOf(endMinute) }),
        days: weekdays.map((weekday) => nameOfWeekday(weekday, i18n.language)).join(', '),
      }),
    }));
  return <Found lines={lines} error={error} />;
}

function Proofs({ entry: { membershipId, skillName } }: Props) {
  const { t } = useTranslation();
  const { day } = useDates();
  const { data, error } = useQualifications(membershipId);
  const lines = data
    ?.filter((proof) => proof.skillName === skillName)
    .map(({ id, validFrom, validUntil }) => ({
      key: id,
      text: validUntil ? t('workforce.fromTo', { from: day(validFrom), to: day(validUntil) }) : t('workforce.fromOn', { from: day(validFrom) }),
    }));
  return <Found lines={lines} error={error} />;
}

/** What our own plan says about the time or the proof that an outside system sent. */
export function OwnPlan(props: Props) {
  switch (props.entry.conflict) {
    case 'Leave': return <Absences {...props} />;
    case 'LeaveRequest': return <Requests {...props} />;
    case 'Shift': return <Shifts {...props} />;
    case 'Qualification': return <Proofs {...props} />;
  }
}
