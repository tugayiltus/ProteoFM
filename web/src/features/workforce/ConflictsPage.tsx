import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { Done } from '../../shell/Done';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { inSite, useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { OwnPlan } from './OwnPlan';
import { SitePicker } from './SitePicker';
import {
  CONFLICT_REVIEWS, OWN_ADDRESS, useDecideConflict, useOutsideConflicts, usePlannedSites, WORKFORCE_ADDRESS,
  type OutsideConflict, type PlannedSite,
} from './workforce';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TEXT_WIDTH = 200;

type Row = OutsideConflict & Record<string, unknown>;

/** Whether the server refused the decision because it is about the signed-in person. */
const isOwnEntry = (error: Error | null) => error instanceof ApiError && error.code === 'schedule.own_leave';

/** What the outside system says, in one line. A time stands on the clock of the site. */
function useOutsideText(timeZone: string) {
  const { t } = useTranslation();
  const { day, dateTimeIn } = useDates();
  return ({ state, startsAt, endsAt, skillName, validFrom, validUntil, isWithdrawn }: OutsideConflict) => {
    if (startsAt !== null && endsAt !== null) {
      const period = { from: dateTimeIn(timeZone, startsAt), to: dateTimeIn(timeZone, endsAt) };
      return state === 'Available' ? t('workforce.outside.there', period) : t('schedule.away', period);
    }

    const skill = skillName ?? '';
    if (isWithdrawn || validFrom === null) {
      return t('workforce.outside.withdrawn', { skill });
    }

    return validUntil === null
      ? t('workforce.outside.proofFrom', { skill, from: day(validFrom) })
      : t('workforce.outside.proof', { skill, from: day(validFrom), to: day(validUntil) });
  };
}

function Conflicts({ site, sites, address }: {
  site: PlannedSite & { timeZone: string }; sites: readonly PlannedSite[]; address: ReturnType<typeof useAddressFilter>;
}) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const textOf = useOutsideText(site.timeZone);
  const review = oneOf(CONFLICT_REVIEWS, address.text('review')) ?? 'Open';
  const { data, error } = useOutsideConflicts(site.id, review, address.page);
  const decide = useMutation({ mutationFn: useDecideConflict() });
  // A decided entry leaves the list of what is open, and its buttons go with it.
  useFocusAfter(decide.isPending);
  const button = (entry: OutsideConflict, isAccepted: boolean) => (
    <Button
      size="sm"
      label={t(isAccepted ? 'workforce.outside.acceptOne' : 'workforce.outside.refuseOne', { name: entry.name, entry: textOf(entry) })}
      isLoading={decide.isPending && decide.variables.entry.id === entry.id && decide.variables.isAccepted === isAccepted}
      isDisabled={decide.isPending && decide.variables.entry.id !== entry.id}
      onClick={() => decide.mutate({ entry, isAccepted })}
    >
      {t(isAccepted ? 'workforce.outside.accept' : 'workforce.outside.refuse')}
    </Button>
  );
  return (
    <VStack gap={4}>
      <ProblemBanner error={decide.error} />
      <Unconfirmed error={decide.error} />
      {isOwnEntry(decide.error) && <HStack><Link href={OWN_ADDRESS}>{t('workforce.own')}</Link></HStack>}
      {decide.isSuccess && (
        <Done text={t(decide.variables.isAccepted ? 'workforce.outside.accepted' : 'workforce.outside.refused', { name: decide.variables.entry.name })} />
      )}
      <ListFrame
        address={address}
        filters={(
          <>
            <SitePicker sites={sites} value={site.id} onChange={(next) => address.change('site', next)} />
            <Selector
              label={t('locations.state')}
              value={review}
              options={CONFLICT_REVIEWS.map((value) => ({ value, label: t(`workforce.outside.reviews.${value}`) }))}
              onChange={(next) => address.change('review', next)}
            />
          </>
        )}
        none={t(review === 'Open' ? 'workforce.outside.noneOpen' : 'workforce.outside.none')}
        error={error}
        data={data}
      >
        <RecordTable<Row>
          aria-label={t('workforce.outside.title')}
          data={data?.items ?? []}
          idKey="id"
          verticalAlign="top"
          columns={[
            {
              key: 'name', header: t('members.person'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ name, conflict }) => (
                <VStack gap={1}>
                  <Text weight="semibold">{name}</Text>
                  <Text color="secondary">{t(`workforce.outside.reasons.${conflict}`)}</Text>
                </VStack>
              ),
            },
            {
              key: 'state', header: t('workforce.outside.theirs'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: (entry) => (
                <VStack gap={1}>
                  <Text>{textOf(entry)}</Text>
                  <Text type="supporting" color="secondary">{t('workforce.outside.received', { time: dateTimeIn(site.timeZone, entry.receivedAt) })}</Text>
                </VStack>
              ),
            },
            {
              key: 'conflict', header: t('workforce.outside.ours'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: (entry) => <OwnPlan entry={entry} site={site} />,
            },
            {
              key: 'review', header: t('workforce.outside.decision'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: (entry) => (
                <VStack gap={2}>
                  {(entry.review === 'Accepted' || entry.review === 'Ignored') && (
                    <HStack><Badge label={t(`workforce.outside.reviews.${entry.review}`)} /></HStack>
                  )}
                  {entry.decidedAt !== null && <Text type="supporting" color="secondary">{dateTimeIn(site.timeZone, entry.decidedAt)}</Text>}
                  <HStack gap={2} wrap="wrap">
                    {entry.review !== 'Accepted' && button(entry, true)}
                    {entry.review !== 'Ignored' && button(entry, false)}
                  </HStack>
                </VStack>
              ),
            },
          ]}
        />
      </ListFrame>
    </VStack>
  );
}

/** What outside systems sent about people and what does not fit our plan. A planner of the site says which of the two counts. */
export default function ConflictsPage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const { timeZone } = useSignedIn().organization;
  const { sites, error } = usePlannedSites();
  const chosen = sites?.find(({ id }) => id === address.id('site')) ?? sites?.[0];
  return (
    <Page
      title={t('workforce.outside.title')}
      actions={<Link href={inSite(WORKFORCE_ADDRESS, address.id('site'))}>{t('workforce.title')}</Link>}
    >
      <Text color="secondary">{t('workforce.outside.help')}</Text>
      <ProblemBanner error={error} />
      {!sites && !error && <Spinner label={t('common.loading')} />}
      {sites && !chosen && <EmptyState title={t('schedule.noSite')} headingLevel={2} />}
      {sites && chosen && <Conflicts key={chosen.id} site={{ ...chosen, timeZone: chosen.timeZone ?? timeZone }} sites={sites} address={address} />}
    </Page>
  );
}
