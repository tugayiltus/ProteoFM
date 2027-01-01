import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ListFrame } from '../../shell/ListFrame';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { RowMenu } from '../../shell/RowMenu';
import { Turned } from '../../shell/Turned';
import { Unconfirmed } from '../../shell/Unconfirmed';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useOrgId } from '../assets/assets';
import { PeopleNames } from '../members/PeopleNames';
import { timeOf } from '../workOrders/repetition';
import { ShiftDialog } from './ShiftDialog';
import { ShiftMembersDialog } from './ShiftMembersDialog';
import { nameOfWeekday } from './weekdays';
import { useSendWorkforce, useShifts, type ShiftItem } from './workforce';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TEXT_WIDTH = 180;
const ACTIONS_WIDTH = 90;

type Row = ShiftItem & Record<string, unknown>;
type Open = { what: 'add' } | { what: 'edit' | 'members'; shift: ShiftItem } | null;

/** The shifts of a site with the people who work in them. */
export function ShiftsTab({ site, address }: { site: string; address: ReturnType<typeof useAddressFilter> }) {
  const { t, i18n } = useTranslation();
  const orgId = useOrgId();
  const send = useSendWorkforce();
  const { data, error } = useShifts(site, address.state, address.page);
  const [open, setOpen] = useState<Open>(null);
  const close = () => setOpen(null);
  const turn = useMutation({
    mutationFn: ({ id, version, name, startMinute, endMinute, weekdays, isActive }: ShiftItem) => {
      const body = { version, name, startMinute, endMinute, weekdays, isActive: !isActive };
      return send(['shift', orgId, id, body], (headers) => (
        unwrap(api.PUT('/api/v1/orgs/{orgId}/shifts/{id}', { params: { path: { orgId, id } }, headers, body }))
      ));
    },
  });
  return (
    <VStack gap={4}>
      <HStack><Button label={t('workforce.addShift')} variant="primary" onClick={() => setOpen({ what: 'add' })} /></HStack>
      <ProblemBanner error={turn.error} />
      <Turned by={turn} />
      <Unconfirmed error={turn.error} />
      <ListFrame
        address={address}
        state={{ label: t('locations.state'), any: t('members.anyState'), names: { active: t('teams.active'), inactive: t('teams.inactive') } }}
        none={t('workforce.noShift')}
        error={error}
        data={data}
      >
        <RecordTable<Row>
          aria-label={t('workforce.shifts')}
          data={data?.items ?? []}
          idKey="id"
          verticalAlign="top"
          columns={[
            {
              key: 'name', header: t('workforce.shift'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ name, isActive }) => (
                <VStack gap={0}>
                  <Text weight="semibold">{name}</Text>
                  {!isActive && <HStack><Badge label={t('teams.inactive')} /></HStack>}
                </VStack>
              ),
            },
            {
              key: 'startMinute', header: t('workforce.hours'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ startMinute, endMinute }) => (
                <VStack gap={0}>
                  <Text>{t('workforce.fromTo', { from: timeOf(startMinute), to: timeOf(endMinute) })}</Text>
                  {endMinute <= startMinute && <Text color="secondary">{t('workforce.overnight')}</Text>}
                </VStack>
              ),
            },
            {
              key: 'weekdays', header: t('workforce.weekdays'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ weekdays }) => <Text>{weekdays.map((day) => nameOfWeekday(day, i18n.language)).join(', ')}</Text>,
            },
            {
              key: 'members', header: t('people.members'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: ({ members }) => <PeopleNames people={members} />,
            },
            {
              key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (shift) => (
                <RowMenu
                  name={shift.name}
                  isActive={shift.isActive}
                  items={[
                    { label: t('departments.edit'), onClick: () => setOpen({ what: 'edit', shift }) },
                    { label: t('people.members'), onClick: () => setOpen({ what: 'members', shift }) },
                  ]}
                  onActivate={() => turn.mutate(shift)}
                  onDeactivate={() => turn.mutate(shift)}
                />
              ),
            },
          ]}
        />
      </ListFrame>
      {(open?.what === 'add' || open?.what === 'edit') && <ShiftDialog site={site} shift={open.what === 'edit' ? open.shift : null} onClose={close} />}
      {open?.what === 'members' && <ShiftMembersDialog shift={open.shift} onClose={close} />}
    </VStack>
  );
}
