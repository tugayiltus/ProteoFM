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
import { ZoneDialog } from './ZoneDialog';
import { ZoneMembersDialog } from './ZoneMembersDialog';
import { placeId, useZonePlaces } from './useZonePlaces';
import { useSendWorkforce, useZones, type ServiceZoneItem } from './workforce';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TEXT_WIDTH = 180;
const ACTIONS_WIDTH = 90;

type Row = ServiceZoneItem & Record<string, unknown>;
type Open = { what: 'add' } | { what: 'edit' | 'members'; zone: ServiceZoneItem } | null;

/** The zones that reach into a site, with their places and people. */
export function ZonesTab({ site, address }: { site: string; address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const send = useSendWorkforce();
  const { data, error } = useZones(site, address.state, address.page);
  const { nameOf, canChange, error: placesError } = useZonePlaces();
  const [open, setOpen] = useState<Open>(null);
  const close = () => setOpen(null);
  const turn = useMutation({
    mutationFn: ({ id, version, name, places, isActive }: ServiceZoneItem) => {
      const body = { version, name, places, isActive: !isActive };
      return send(['zone', orgId, id, body], (headers) => (
        unwrap(api.PUT('/api/v1/orgs/{orgId}/service-zones/{id}', { params: { path: { orgId, id } }, headers, body }))
      ));
    },
  });
  return (
    <VStack gap={4}>
      <Text color="secondary">{t('workforce.zonesHelp')}</Text>
      <HStack><Button label={t('workforce.addZone')} variant="primary" onClick={() => setOpen({ what: 'add' })} /></HStack>
      <ProblemBanner error={turn.error ?? placesError} />
      <Turned by={turn} />
      <Unconfirmed error={turn.error} />
      <ListFrame
        address={address}
        state={{ label: t('locations.state'), any: t('members.anyState'), names: { active: t('teams.active'), inactive: t('teams.inactive') } }}
        none={t('workforce.noZone')}
        error={error}
        data={data}
      >
        <RecordTable<Row>
          aria-label={t('workforce.zones')}
          data={data?.items ?? []}
          idKey="id"
          verticalAlign="top"
          columns={[
            {
              key: 'name', header: t('workforce.zone'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ name, isActive }) => (
                <VStack gap={0}>
                  <Text weight="semibold">{name}</Text>
                  {!isActive && <HStack><Badge label={t('teams.inactive')} /></HStack>}
                </VStack>
              ),
            },
            {
              key: 'places', header: t('workforce.zonePlaces'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: ({ places }) => (
                <VStack gap={0}>
                  {places.map(placeId).map((id) => <Text key={id}>{nameOf(id) ?? t('workforce.otherPlace')}</Text>)}
                </VStack>
              ),
            },
            {
              key: 'members', header: t('people.members'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: ({ members }) => <PeopleNames people={members} />,
            },
            {
              key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (zone) => (canChange(zone) ? (
                <RowMenu
                  name={zone.name}
                  isActive={zone.isActive}
                  items={[
                    { label: t('departments.edit'), onClick: () => setOpen({ what: 'edit', zone }) },
                    { label: t('people.members'), onClick: () => setOpen({ what: 'members', zone }) },
                  ]}
                  onActivate={() => turn.mutate(zone)}
                  onDeactivate={() => turn.mutate(zone)}
                />
              ) : <Text color="secondary">{t('workforce.otherSites')}</Text>),
            },
          ]}
        />
      </ListFrame>
      {(open?.what === 'add' || open?.what === 'edit') && <ZoneDialog site={site} zone={open.what === 'edit' ? open.zone : null} onClose={close} />}
      {open?.what === 'members' && <ZoneMembersDialog site={site} zone={open.zone} onClose={close} />}
    </VStack>
  );
}
