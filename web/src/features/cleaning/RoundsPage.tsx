import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { oneOf } from '../assets/assets';
import { SiteFilter } from '../reports/SiteFilter';
import { PROGRAMS_ADDRESS } from './programs';
import { ROUND_COLORS, roundAddress, STATE_FILTERS, useRounds, type RoundItem } from './rounds';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 200;
const CELL_WIDTH = 150;
const MINE = 'mine';
const SITE_RIGHTS = ['ViewWorkOrders'] as const;

/** The rounds of the cleaning programs, the newest first. */
export default function RoundsPage() {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const address = useAddressFilter();
  const shown = address.text('show') === MINE ? MINE : null;
  const state = oneOf(STATE_FILTERS, address.text('status'));
  const program = address.id('program');
  const { data, error } = useRounds({ mine: shown === MINE, state, site: address.id('site'), program, page: address.page });
  const programName = data?.items.find(({ round }) => round.programId === program)?.round.programName;
  return (
    <Page title={t('cleaningRounds.title')} actions={<Link href={PROGRAMS_ADDRESS}>{t('cleaningPrograms.title')}</Link>}>
      <ListFrame
        address={address}
        filters={(
          <>
            <Selector
              label={t('cleaningRounds.show')}
              value={shown}
              placeholder={t('cleaningRounds.all')}
              options={[{ value: MINE, label: t('cleaningRounds.mine') }]}
              onChange={(value) => address.change('show', value)}
              hasClear
            />
            <Selector
              label={t('requests.status')}
              value={state}
              placeholder={t('cleaningRounds.anyState')}
              options={STATE_FILTERS.map((value) => ({ value, label: t(`cleaningRounds.states.${value}`) }))}
              onChange={(value) => address.change('status', value)}
              hasClear
            />
            <SiteFilter address={address} rights={SITE_RIGHTS} />
            {program && (
              <Token
                label={programName ? t('cleaningPrograms.chosen', { name: programName }) : t('cleaningPrograms.one')}
                onRemove={() => address.change('program', null)}
              />
            )}
          </>
        )}
        none={t('cleaningRounds.none')}
        error={error}
        data={data}
      >
        <RecordTable<RoundItem & Record<string, unknown>>
          aria-label={t('cleaningRounds.title')}
          idKey="id"
          data={data?.items ?? []}
          columns={[
            {
              key: 'round', header: t('cleaningPrograms.one'), width: proportional(2, { minWidth: TITLE_WIDTH }),
              renderCell: ({ id, round, zoneName, shift }) => (
                <VStack gap={0}>
                  <Link href={roundAddress(id)}>{round.programName}</Link>
                  <Text type="supporting" color="secondary">{[round.facilityName, zoneName, shift].join(' · ')}</Text>
                </VStack>
              ),
            },
            {
              key: 'state', header: t('requests.status'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ state: current, repeats }) => (
                <VStack gap={0}>
                  <HStack><Badge variant={ROUND_COLORS[current]} label={t(`cleaningRounds.states.${current}`)} /></HStack>
                  {repeats && <Text type="supporting" color="secondary">{t(`cleaningRounds.repeats.${repeats}`)}</Text>}
                </VStack>
              ),
            },
            {
              key: 'startsAt', header: t('cleaningRounds.from'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ round }) => <Text>{dateTimeIn(round.timeZone, round.startsAt)}</Text>,
            },
            {
              key: 'dueAt', header: t('workOrders.due'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ round }) => <Text>{dateTimeIn(round.timeZone, round.dueAt)}</Text>,
            },
            {
              key: 'cleaned', header: t('cleaningRounds.places'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ cleaned, round }) => <Text>{t('cleaningRounds.progress', { cleaned, all: round.checkpoints })}</Text>,
            },
          ]}
        />
      </ListFrame>
    </Page>
  );
}
