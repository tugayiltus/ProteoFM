import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDebounced } from '../../shell/useDebounced';
import { oneOf } from '../assets/assets';
import { typeName, useAllWorkTypes } from '../workCatalog/workCatalog';
import { WorkTypeLimitDialog } from './WorkTypeLimitDialog';
import { LIMITS, useWorkTypeLimits, type MemberWorkTypes } from './workTypeLimits';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const PERSON_WIDTH = 220;
const TYPES_WIDTH = 260;
const ACTIONS_WIDTH = 140;

/** Which kinds of work each member may see and do. The limit narrows what the roles allow, and never widens it. */
export default function WorkTypeLimitsPage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const type = address.id('type');
  const limit = oneOf(LIMITS, address.text('limit'));
  const { data, error } = useWorkTypeLimits({ search: useDebounced(address.search), type, limit, page: address.page });
  const { data: types, error: typesError } = useAllWorkTypes(true);
  const [open, setOpen] = useState<MemberWorkTypes | null>(null);
  return (
    <Page title={t('workTypeLimits.title')}>
      <Text type="supporting">{t('workTypeLimits.help')}</Text>
      <ProblemBanner error={typesError} />
      <ListFrame
        address={address}
        searchLabel={t('members.search')}
        filters={(
          <>
            <Selector
              label={t('workTypeLimits.limit')}
              value={limit}
              placeholder={t('workTypeLimits.anyLimit')}
              options={LIMITS.map((value) => ({ value, label: t(`workTypeLimits.${value}`) }))}
              onChange={(value) => address.change('limit', value)}
              hasClear
            />
            <Selector
              label={t('approvals.workType')}
              value={type}
              placeholder={t('workOrders.anyType')}
              options={(types ?? []).map((one) => ({ value: one.id, label: typeName(t, one) }))}
              onChange={(value) => address.change('type', value)}
              hasClear
              hasSearch
            />
          </>
        )}
        none={t('members.none')}
        error={error}
        data={data}
      >
        <RecordTable<MemberWorkTypes & Record<string, unknown>>
          aria-label={t('workTypeLimits.title')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'displayName', header: t('members.person'), width: proportional(1, { minWidth: PERSON_WIDTH }),
              renderCell: ({ displayName, email, isActive }) => (
                <VStack gap={0}>
                  <HStack gap={2} wrap="wrap">
                    <Text weight="semibold">{displayName}</Text>
                    {!isActive && <Badge variant="neutral" label={t('members.inactive')} />}
                  </HStack>
                  {email && <Text type="supporting" color="secondary">{email}</Text>}
                </VStack>
              ),
            },
            {
              key: 'workTypes', header: t('workTypeLimits.kinds'), width: proportional(2, { minWidth: TYPES_WIDTH }),
              renderCell: ({ workTypes }) => (
                <Text>
                  {workTypes.length === 0
                    ? t('workTypeLimits.unlimited')
                    : workTypes.map((one) => typeName(t, one)).sort((one, other) => one.localeCompare(other)).join(', ')}
                </Text>
              ),
            },
            {
              key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (member) => (member.isOwn ? <Text type="supporting">{t('workTypeLimits.own')}</Text> : (
                <Button
                  label={t('workTypeLimits.changeFor', { name: member.displayName })}
                  variant="ghost"
                  isDisabled={types === undefined}
                  onClick={() => setOpen(member)}
                >
                  {t('workTypeLimits.change')}
                </Button>
              )),
            },
          ]}
        />
      </ListFrame>
      {open && types && <WorkTypeLimitDialog member={open} types={types} onClose={() => setOpen(null)} />}
    </Page>
  );
}
