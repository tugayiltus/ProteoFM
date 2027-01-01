import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowed } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { typeName } from '../workCatalog/workCatalog';
import { CodeDialog } from './CodeDialog';
import { useMachineCodes, type MachineCodeItem } from './machines';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 150;
const MEANING_WIDTH = 220;
/** The words of the filter in the address. */
const NAMED = ['no', 'yes'] as const;

type Row = MachineCodeItem & Record<string, unknown>;

/** What the codes of the machines mean, and which of them open a downtime. */
export default function MachineCodesPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const address = useAddressFilter();
  const named = oneOf(NAMED, address.text('named'));
  const { data, error } = useMachineCodes({ isNamed: named && named === 'yes', page: address.page });
  const [open, setOpen] = useState<MachineCodeItem | 'new' | null>(null);
  // A code that got its meaning leaves the list of those without one, and its button with it.
  useFocusAfter(open !== null);
  const canChange = isAllowed(account, 'ManageWorkOrders');
  return (
    <Page
      title={t('nav.machineCodes')}
      actions={canChange && <Button label={t('machines.newCode')} variant="primary" onClick={() => setOpen('new')} />}
    >
      <VStack gap={2}>
        <Text>{t('machines.codesIntro')}</Text>
        {!canChange && <Text>{t('machines.wholeOrganization')}</Text>}
      </VStack>
      <ListFrame
        address={address}
        filters={(
          <Selector
            label={t('machines.meaning')}
            value={named}
            placeholder={t('machines.anyMeaning')}
            options={NAMED.map((value) => ({ value, label: t(value === 'no' ? 'machines.noMeaning' : 'machines.withMeaning') }))}
            onChange={(value) => address.change('named', value)}
            hasClear
          />
        )}
        none={t('machines.noCodes')}
        error={error}
        data={data}
      >
        <RecordTable<Row>
          aria-label={t('nav.machineCodes')}
          idKey="id"
          data={data?.items ?? []}
          columns={[
            {
              key: 'code', header: t('machines.code'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ code, sourceSystem }) => (
                <VStack gap={0}>
                  <Text>{code}</Text>
                  <Text type="supporting" color="secondary">{sourceSystem}</Text>
                </VStack>
              ),
            },
            {
              key: 'meaning', header: t('machines.meaning'), width: proportional(2, { minWidth: MEANING_WIDTH }),
              renderCell: ({ meaning }) => (
                meaning === null ? <HStack><Badge variant="warning" label={t('machines.noMeaning')} /></HStack> : <Text>{meaning}</Text>
              ),
            },
            {
              key: 'opens', header: t('machines.opens'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ isDowntime }) => <Text>{t(isDowntime ? 'machines.opensDowntime' : 'machines.opensAlarm')}</Text>,
            },
            {
              key: 'workType', header: t('approvals.workType'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ workType }) => <Text>{workType ? typeName(t, workType) : '–'}</Text>,
            },
            {
              key: 'category', header: t('requests.category'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ category }) => <Text>{category?.name ?? '–'}</Text>,
            },
            {
              key: 'priority', header: t('requestCategories.priority'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ priority }) => <Text>{priority ? t(`priority.${priority}`) : '–'}</Text>,
            },
            ...(canChange ? [{
              key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: (item: Row) => (
                <Button label={`${t('departments.edit')}: ${item.code}`} variant="ghost" onClick={() => setOpen(item)}>
                  {t('departments.edit')}
                </Button>
              ),
            }] : []),
          ]}
        />
      </ListFrame>
      {open && <CodeDialog {...(open !== 'new' && { edited: open })} onClose={() => setOpen(null)} />}
    </Page>
  );
}
