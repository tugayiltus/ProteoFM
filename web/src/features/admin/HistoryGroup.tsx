import { Spinner } from '@astryxdesign/core/Spinner';
import { Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import en from '../../i18n/locales/en.json';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { useDates } from '../../shell/useDates';
import { useHistory } from './connections';

type EventName = keyof typeof en.providerEvent;

const isEventName = (name: string): name is EventName => name in en.providerEvent;

/** The latest changes and tests of the connection. An event that this version does not know keeps its name. */
export function HistoryGroup({ id }: { id: string }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { data: events, error } = useHistory(id);
  const text = (action: string) => {
    const name = action.replaceAll('.', '_');
    return isEventName(name) ? t(`providerEvent.${name}`) : action;
  };
  return (
    <SettingsGroup title={t('providers.history')}>
      <ProblemBanner error={error} />
      {!events && !error && <Spinner label={t('common.loading')} />}
      {events?.length === 0 && <Text type="body">{t('providers.noHistory')}</Text>}
      {events && events.length > 0 && (
        <Table
          data={events}
          idKey="id"
          columns={[
            { key: 'occurredAt', header: t('providers.time'), renderCell: ({ occurredAt }) => dateTime(occurredAt) },
            { key: 'action', header: t('providers.action'), renderCell: ({ action }) => text(action) },
          ]}
        />
      )}
    </SettingsGroup>
  );
}
