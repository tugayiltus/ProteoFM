import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { useDates } from '../../shell/useDates';
import { PositionText } from './PositionText';
import { useLiveBoard, type LiveBoard, type LivePerson } from './useLiveBoard';

const NAME_WIDTH = 160;
const POSITION_WIDTH = 180;
const TIME_WIDTH = 150;
/** How often the page looks whether a position has become old. It asks nobody for that. */
const LOOK_MS = 10_000;
/** The rule of the server: a position is old when two of them are missing, and one minute more for the way and the clocks. */
const MISSED = 2;
const GRACE_MS = 60_000;

type Row = LivePerson & Record<string, unknown>;

/** The time that goes on while no news comes. */
function useNow() {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), LOOK_MS);
    return () => clearInterval(timer);
  }, []);
  return now;
}

/** A position gets old also when nothing comes any more, so the page goes on counting from the time that the server has given. */
function isOldNow(measuredAt: string, { at, samplingSeconds }: LiveBoard, passed: number) {
  const age = Date.parse(at) - Date.parse(measuredAt) + Math.max(0, passed);
  return samplingSeconds !== null && age > MISSED * samplingSeconds * 1000 + GRACE_MS;
}

/** Who shares a position in this site right now. */
export function LiveBoardView({ facilityId }: { facilityId: string }) {
  const { t } = useTranslation();
  const dates = useDates();
  const now = useNow();
  const { board, readAt, loss, error, retry } = useLiveBoard(facilityId);
  if (loss) {
    return (
      <VStack gap={4}>
        <ProblemBanner error={error} />
        <Banner
          role="status"
          status="warning"
          container="card"
          title={t(`sharing.loss.${loss}`)}
          description={t('sharing.lossHelp')}
          endContent={loss === 'Ended' && <Button label={t('common.retry')} onClick={retry} />}
        />
      </VStack>
    );
  }

  if (!board) {
    return <Spinner label={t('common.loading')} />;
  }

  if (!board.isCollecting) {
    return <Banner role="status" status="info" container="card" title={t('sharing.off')} description={t('sharing.offHelp')} />;
  }

  if (board.people.length === 0) {
    return <EmptyState headingLevel={2} title={t('sharing.nobody')} description={t('sharing.nobodyHelp')} />;
  }

  return (
    <RecordTable<Row>
      aria-label={t('nav.liveBoard')}
      data={board.people}
      idKey="sessionId"
      columns={[
        {
          key: 'person',
          header: t('sharing.viewer'),
          width: proportional(NAME_WIDTH, { minWidth: NAME_WIDTH }),
          renderCell: ({ person, isPaused }) => (
            <VStack gap={0}>
              <Text weight="semibold">{person.name}</Text>
              {isPaused && <Text>{t('sharing.hasBreak')}</Text>}
            </VStack>
          ),
        },
        {
          key: 'point',
          header: t('sharing.position'),
          width: proportional(POSITION_WIDTH, { minWidth: POSITION_WIDTH }),
          renderCell: ({ point }) => (point
            ? <PositionText point={point} isOld={point.isOld || isOldNow(point.measuredAt, board, now - readAt)} />
            : <Text color="secondary">{t('sharing.noPoint')}</Text>),
        },
        {
          key: 'measuredAt',
          header: t('sharing.measuredAt'),
          width: proportional(TIME_WIDTH, { minWidth: TIME_WIDTH }),
          renderCell: ({ point }) => point && <Text>{dates.dateTime(point.measuredAt)}</Text>,
        },
        {
          key: 'endsAt',
          header: t('sharing.shiftEnd'),
          width: proportional(TIME_WIDTH, { minWidth: TIME_WIDTH }),
          renderCell: ({ endsAt }) => <Text>{dates.dateTime(endsAt)}</Text>,
        },
      ]}
    />
  );
}
