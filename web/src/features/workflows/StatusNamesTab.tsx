import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { LOCALES } from '../../i18n';
import { RecordTable } from '../../shell/RecordTable';
import { useSignedIn } from '../../shell/useSignedIn';
import { STATUS_COLORS, WORK_STATUSES, type WorkOrderStatus } from '../workOrders/workOrders';
import { StatusNamesDialog } from './StatusNamesDialog';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const BASE_WIDTH = 180;
const NAMES_WIDTH = 240;
const ACTIONS_WIDTH = 170;

const STATES: readonly WorkOrderStatus[] = ['PendingApproval', ...WORK_STATUSES];

type Row = { id: WorkOrderStatus; names: Readonly<Record<string, string>> } & Record<string, unknown>;

/** The states of the app with the words that the organization uses for them. */
export function StatusNamesTab() {
  const { t } = useTranslation();
  const { statusNames } = useSignedIn();
  const [editing, setEditing] = useState<Row | null>(null);
  const rows: Row[] = STATES.map((id) => ({ id, names: statusNames?.find(({ status }) => status === id)?.names ?? {} }));
  return (
    <>
      <Text type="supporting">{t('workflows.states.help')}</Text>
      <RecordTable<Row>
        aria-label={t('workflows.tab.states')}
        data={rows}
        idKey="id"
        columns={[
          {
            key: 'base', header: t('workflows.states.base'), width: proportional(1, { minWidth: BASE_WIDTH }),
            renderCell: ({ id }) => <HStack><Badge variant={STATUS_COLORS[id]} label={t(`workStatus.${id}`)} /></HStack>,
          },
          {
            key: 'own', header: t('workflows.states.own'), width: proportional(2, { minWidth: NAMES_WIDTH }),
            renderCell: ({ names }) => (
              <VStack gap={0}>
                {LOCALES.flatMap((locale) => (names[locale]
                  ? [<Text key={locale}>{t('workflows.states.nameIn', { language: t(`language.${locale}`), name: names[locale] })}</Text>]
                  : []))}
                {LOCALES.every((locale) => !names[locale]) && <Text color="secondary">{t('workflows.states.appName')}</Text>}
              </VStack>
            ),
          },
          {
            key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: ACTIONS_WIDTH }),
            renderCell: (row) => (
              <Button label={t('workflows.states.changeFor', { name: t(`workStatus.${row.id}`) })} variant="ghost" onClick={() => setEditing(row)}>
                {t('workflows.states.change')}
              </Button>
            ),
          },
        ]}
      />
      {editing && <StatusNamesDialog status={editing.id} names={editing.names} onClose={() => setEditing(null)} />}
    </>
  );
}
