import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowed } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Done } from '../../shell/Done';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { IntegrationTabs } from './IntegrationTabs';
import { NewMatchDialog } from './NewMatchDialog';
import { INBOX_ADDRESS, useAllConnections, useMatches, useRemoveMatch, type OutsidePersonItem } from './integrations';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TEXT_WIDTH = 160;
const ACTION_WIDTH = 120;

type MatchRow = OutsidePersonItem & Record<string, unknown>;

/** Which member each number of an outside system stands for. */
export default function PeoplePage() {
  const { t } = useTranslation();
  const dates = useDates();
  const account = useSignedIn();
  const address = useAddressFilter();
  const system = address.text('system') || null;
  const { error: connectionsError } = useAllConnections();
  const { data, error } = useMatches(system, address.page);
  const canManage = isAllowed(account, 'ManageIntegrations');
  const remove = useRemoveMatch();
  const [isAdding, setIsAdding] = useState(false);
  const [done, setDone] = useState<'matched' | 'removed' | null>(null);
  useFocusAfter(isAdding);
  const add = canManage && <Button label={t('integrations.people.add')} variant="primary" onClick={() => { setDone(null); setIsAdding(true); }} />;
  return (
    <Page title={t('integrations.people.title')} actions={add}>
      <IntegrationTabs current="people" />
      <Text>{t('integrations.people.help')}</Text>
      {done && <Done text={t(`integrations.people.${done}`)} />}
      {done === 'matched' && <HStack><Link href={`${INBOX_ADDRESS}?state=Failed`}>{t('integrations.people.toWaiting')}</Link></HStack>}
      <ListFrame
        address={address}
        filters={canManage && <SystemFilter value={system} onChange={(value) => address.change('system', value)} />}
        none={t('integrations.people.none')}
        error={error ?? connectionsError}
        data={data}
      >
        <RecordTable<MatchRow>
          aria-label={t('integrations.people.title')}
          idKey="id"
          data={data?.items.map((item) => ({ ...item })) ?? []}
          columns={[
            {
              key: 'outsideId',
              header: t('integrations.people.number'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ outsideId }) => <Text>{outsideId}</Text>,
            },
            {
              key: 'name',
              header: t('members.person'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ name }) => <Text>{name}</Text>,
            },
            {
              key: 'sourceSystem',
              header: t('integrations.system'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ sourceSystem }) => <Text>{sourceSystem}</Text>,
            },
            {
              key: 'createdAt',
              header: t('integrations.people.since'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ createdAt }) => <Text>{dates.dateTime(createdAt)}</Text>,
            },
            {
              key: 'actions',
              header: t('members.actions'),
              width: proportional(1, { minWidth: ACTION_WIDTH }),
              renderCell: ({ id, outsideId, name, sourceSystem }) => (
                <ConfirmButton
                  label={t('integrations.people.remove', { number: outsideId })}
                  question={t('integrations.people.removeQuestion', { number: outsideId, system: sourceSystem, name })}
                  onConfirm={async () => {
                    setDone(null);
                    await remove(id);
                    setDone('removed');
                  }}
                >
                  {t('common.remove')}
                </ConfirmButton>
              ),
            },
          ]}
        />
      </ListFrame>
      {isAdding && <NewMatchDialog onSaved={() => setDone('matched')} onClose={() => setIsAdding(false)} />}
    </Page>
  );
}

function SystemFilter({ value, onChange }: { value: string | null; onChange: (value: string | null) => void }) {
  const { t } = useTranslation();
  const { data } = useAllConnections();
  // A match outlives its connection, so closed ones count too, and also what the address names.
  const systems = [...new Set([...(value ? [value] : []), ...(data ?? []).map(({ sourceSystem }) => sourceSystem)])];
  return (
    <Selector
      label={t('integrations.system')}
      placeholder={t('integrations.people.anySystem')}
      options={systems.map((system) => ({ value: system, label: system }))}
      value={value}
      onChange={onChange}
      hasClear
    />
  );
}
