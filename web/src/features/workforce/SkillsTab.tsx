import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isAllowed } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { RowMenu } from '../../shell/RowMenu';
import { Turned } from '../../shell/Turned';
import { Unconfirmed } from '../../shell/Unconfirmed';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { useOrgId } from '../assets/assets';
import { SkillDialog } from './SkillDialog';
import { useTypeOptions } from './useTypeOptions';
import { useSendWorkforce, useSkills, type SkillItem } from './workforce';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TEXT_WIDTH = 180;
const ACTIONS_WIDTH = 90;

type Row = SkillItem & Record<string, unknown>;

/** The skills of the organization. Only who keeps the catalogs changes them, because they count in every site. */
export function SkillsTab({ address }: { address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const canManage = isAllowed(useSignedIn(), 'ManageCategories');
  const send = useSendWorkforce();
  const { data, error } = useSkills(address.state, address.page);
  const { nameOf, error: typesError } = useTypeOptions();
  const [open, setOpen] = useState<{ skill: SkillItem | null } | null>(null);
  const turn = useMutation({
    mutationFn: ({ id, version, name, workTypeIds, isActive }: SkillItem) => {
      const body = { version, name, workTypeIds, isActive: !isActive };
      return send(['skill', orgId, id, body], (headers) => (
        unwrap(api.PUT('/api/v1/orgs/{orgId}/skills/{id}', { params: { path: { orgId, id } }, headers, body }))
      ));
    },
  });
  return (
    <VStack gap={4}>
      {canManage
        ? <HStack><Button label={t('workforce.addSkill')} variant="primary" onClick={() => setOpen({ skill: null })} /></HStack>
        : <Text color="secondary">{t('workforce.skillsReadOnly')}</Text>}
      <ProblemBanner error={turn.error ?? typesError} />
      <Turned by={turn} />
      <Unconfirmed error={turn.error} />
      <ListFrame
        address={address}
        state={{ label: t('locations.state'), any: t('members.anyState'), names: { active: t('teams.active'), inactive: t('teams.inactive') } }}
        none={t('workforce.noSkills')}
        error={error}
        data={data}
      >
        <RecordTable<Row>
          aria-label={t('workforce.skills')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'name', header: t('workforce.skill'), width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ name, isActive, needsQualification }) => (
                <VStack gap={0}>
                  <Text weight="semibold">{name}</Text>
                  {needsQualification && <Text color="secondary">{t('workforce.needsQualification')}</Text>}
                  {!isActive && <HStack><Badge label={t('teams.inactive')} /></HStack>}
                </VStack>
              ),
            },
            {
              key: 'workTypeIds', header: t('workforce.neededFor'), width: proportional(2, { minWidth: TEXT_WIDTH }),
              renderCell: ({ workTypeIds }) => <Text>{workTypeIds.length > 0 ? workTypeIds.map(nameOf).join(', ') : t('workforce.noType')}</Text>,
            },
            ...(canManage ? [{
              key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: ACTIONS_WIDTH }),
              renderCell: (skill: Row) => (
                <RowMenu
                  name={skill.name}
                  isActive={skill.isActive}
                  items={[{ label: t('departments.edit'), onClick: () => setOpen({ skill }) }]}
                  onActivate={() => turn.mutate(skill)}
                  onDeactivate={() => turn.mutate(skill)}
                />
              ),
            }] : []),
          ]}
        />
      </ListFrame>
      {open && <SkillDialog skill={open.skill} onClose={() => setOpen(null)} />}
    </VStack>
  );
}
