import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { RecordTable } from '../../shell/RecordTable';
import { useDates } from '../../shell/useDates';
import { HistoryPart } from '../measurements/HistoryPart';
import { useConnectionEvents, type ConnectionEvent } from './channels';

const CELL_WIDTH = 150;

/** When the values of a channel stayed away. One that still lasts stands first. */
export function ConnectionEvents({ channelId }: { channelId: string }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  // The page number in the address belongs to the values of the source.
  const [page, setPage] = useState(1);
  const { data, error } = useConnectionEvents(channelId, page);
  const ending = ({ endedAt, nextSampleAt }: ConnectionEvent) => {
    if (nextSampleAt) {
      return dateTime(nextSampleAt);
    }

    return endedAt ? t('channels.endedUnused', { time: dateTime(endedAt) }) : t('channels.stillLost');
  };
  return (
    <HistoryPart title={t('channels.breaks')} none={t('channels.noBreaks')} data={data} error={error} page={page} onPage={setPage}>
      <Text>{t('channels.breaksHelp')}</Text>
      <RecordTable<ConnectionEvent & Record<string, unknown>>
        aria-label={t('channels.breaks')}
        idKey="id"
        data={data?.items ?? []}
        columns={[
          {
            key: 'openedAt', header: t('channels.lostSince'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ openedAt }) => <Text>{dateTime(openedAt)}</Text>,
          },
          {
            key: 'endedAt', header: t('channels.backSince'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: (event) => <Text>{ending(event)}</Text>,
          },
          {
            key: 'lastSampleAt', header: t('channels.lastBefore'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ lastSampleAt }) => <Text>{dateTime(lastSampleAt)}</Text>,
          },
        ]}
      />
    </HistoryPart>
  );
}
