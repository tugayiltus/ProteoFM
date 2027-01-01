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
import { ResultBadge } from './ResultBadge';
import { PROGRAMS_ADDRESS } from './programs';
import { ROUND_COLORS, ROUND_STATES, roundAddress, useRounds, type RoundItem } from './rounds';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 190;
const CELL_WIDTH = 150;
const RESULT_WIDTH = 134;
const MINE = 'mine';
const SITE_RIGHTS = ['ViewWorkOrders'] as const;

/** The rounds of the inspection programs, the newest first. */
export default function RoundsPage() {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const address = useAddressFilter();
  const shown = address.text('show') === MINE ? MINE : null;
  const state = oneOf(ROUND_STATES, address.text('status'));
  const program = address.id('program');
  const { data, error } = useRounds({ mine: shown === MINE, state, site: address.id('site'), program, page: address.page });
  const programName = data?.items.find(({ programId }) => programId === program)?.programName;
  return (
    <Page title={t('inspectionRounds.title')} actions={<Link href={PROGRAMS_ADDRESS}>{t('inspectionPrograms.title')}</Link>}>
      <ListFrame
        address={address}
        filters={(
          <>
            <Selector
              label={t('inspections.show')}
              value={shown}
              placeholder={t('inspectionRounds.all')}
              options={[{ value: MINE, label: t('inspectionRounds.mine') }]}
              onChange={(value) => address.change('show', value)}
              hasClear
            />
            <Selector
              label={t('requests.status')}
              value={state}
              placeholder={t('inspections.anyStatus')}
              options={ROUND_STATES.map((value) => ({ value, label: t(`inspectionRounds.states.${value}`) }))}
              onChange={(value) => address.change('status', value)}
              hasClear
            />
            <SiteFilter address={address} rights={SITE_RIGHTS} />
            {program && (
              <Token
                label={programName ? t('inspectionPrograms.chosen', { name: programName }) : t('inspectionPrograms.one')}
                onRemove={() => address.change('program', null)}
              />
            )}
          </>
        )}
        none={t('inspectionRounds.none')}
        error={error}
        data={data}
      >
        <RecordTable<RoundItem & Record<string, unknown>>
          aria-label={t('inspectionRounds.title')}
          idKey="id"
          data={data?.items ?? []}
          columns={[
            {
              key: 'programName', header: t('inspectionPrograms.one'), width: proportional(2, { minWidth: TITLE_WIDTH }),
              renderCell: ({ id, programName: name, facilityName, teamName }) => (
                <VStack gap={0}>
                  <Link href={roundAddress(id)}>{name}</Link>
                  <Text type="supporting" color="secondary">{[facilityName, teamName].filter(Boolean).join(' · ')}</Text>
                </VStack>
              ),
            },
            {
              key: 'state', header: t('requests.status'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ state: current }) => (
                <HStack><Badge variant={ROUND_COLORS[current]} label={t(`inspectionRounds.states.${current}`)} /></HStack>
              ),
            },
            {
              key: 'startsAt', header: t('inspectionRounds.from'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ startsAt, timeZone }) => <Text>{dateTimeIn(timeZone, startsAt)}</Text>,
            },
            {
              key: 'dueAt', header: t('workOrders.due'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ dueAt, timeZone }) => <Text>{dateTimeIn(timeZone, dueAt)}</Text>,
            },
            {
              key: 'settled', header: t('inspectionRounds.checkpoints'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ settled, checkpoints }) => <Text>{t('inspectionRounds.settled', { settled, all: checkpoints })}</Text>,
            },
            {
              key: 'score', header: t('inspections.result'), width: proportional(1, { minWidth: RESULT_WIDTH }),
              renderCell: ({ state: current, isNonconforming, score }) => (
                current === 'Finished' ? <ResultBadge isNonconforming={isNonconforming} score={score} /> : <Text>–</Text>
              ),
            },
          ]}
        />
      </ListFrame>
    </Page>
  );
}
