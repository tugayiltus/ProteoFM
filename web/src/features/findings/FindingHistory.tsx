import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { PAGE_SIZE, useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { findingAction, useFindingHistory, type FindingHistoryItem } from './findings';

const CELL_WIDTH = 140;

/** Who had the correction and who got it. */
function Move({ item: { fromName, toName } }: { item: FindingHistoryItem }) {
  const { t } = useTranslation();
  if (!fromName && !toName) {
    return null;
  }

  const text = fromName && toName ? 'movedFromTo' : toName ? 'movedTo' : 'movedFrom';
  return <Text color="secondary">{t(`workOrders.${text}`, { from: fromName, to: toName })}</Text>;
}

/** Every step of a finding, the latest first. */
export function FindingHistory({ id }: { id: string }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { page, change } = useAddressFilter();
  const { data, error } = useFindingHistory(id, page);
  return (
    <SettingsGroup title={t('assets.history')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <RecordTable<FindingHistoryItem & Record<string, unknown>>
          aria-label={t('assets.history')}
          data={data.items}
          idKey="id"
          columns={[
            {
              key: 'action', header: t('assets.change'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: (item) => (
                <VStack>
                  <Text>{t(`findings.actions.${findingAction(item.action)}`)}</Text>
                  <Move item={item} />
                </VStack>
              ),
            },
            {
              key: 'actorName', header: t('members.person'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ actorName }) => <Text>{actorName ?? '–'}</Text>,
            },
            {
              key: 'occurredAt', header: t('assets.when'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ occurredAt }) => <Text>{dateTime(occurredAt)}</Text>,
            },
          ]}
        />
      )}
      {data && data.total > PAGE_SIZE && (
        <Pagination label={t('checks.pages', { list: t('assets.history') })} page={page} onChange={(next) => change('page', String(next))} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
    </SettingsGroup>
  );
}
