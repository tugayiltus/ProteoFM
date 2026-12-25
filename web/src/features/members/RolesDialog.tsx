import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { Dialog, DialogHeader } from '@astryxdesign/core/Dialog';
import { Layout, LayoutContent, LayoutFooter } from '@astryxdesign/core/Layout';
import { MultiSelector } from '@astryxdesign/core/MultiSelector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isConflict } from '../../api/queries';
import { isAllowed, isAllowedIn } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useSignedIn } from '../../shell/useSignedIn';
import type { LocationItem } from '../locations/locations';
import { SITE_ROLES, useRefreshMembers, type Grant, type MemberItem, type SiteRole } from './members';

const DIALOG_WIDTH = 560;

type Choice = Record<SiteRole, string[]>;

const sitesOf = (grants: readonly Grant[], role: SiteRole) =>
  grants.flatMap((grant) => (grant.role === role && grant.facilityId !== null ? [grant.facilityId] : []));

const isSame = (one: readonly string[], other: readonly string[]) =>
  one.length === other.length && one.every((id) => other.includes(id));

interface Props { member: MemberItem; locations: readonly LocationItem[]; onClose: () => void }

/** All roles of one person, saved in one step. The person who opens it sees only the sites that they manage. */
export function RolesDialog({ member, locations, onClose }: Props) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const refresh = useRefreshMembers();
  // What the person saw stays the base. A list that is read again meanwhile must not change the choice.
  const [start] = useState(member);
  const [first] = useState<Choice>(() => ({
    FacilityAdmin: sitesOf(member.grants, 'FacilityAdmin'),
    Planner: sitesOf(member.grants, 'Planner'),
    Technician: sitesOf(member.grants, 'Technician'),
    Requester: sitesOf(member.grants, 'Requester'),
  }));
  const wasAdministrator = start.grants.some(({ role }) => role === 'OrgAdmin');
  const [isAdministrator, setIsAdministrator] = useState(wasAdministrator);
  const [choice, setChoice] = useState(first);
  const save = useMutation({
    mutationFn: () => {
      const grants: Grant[] = [
        ...(isAdministrator ? [{ role: 'OrgAdmin' as const, facilityId: null }] : []),
        ...SITE_ROLES.flatMap((role) => choice[role].map((facilityId) => ({ role, facilityId }))),
      ];
      return unwrap(api.PUT('/api/v1/orgs/{orgId}/members/{id}/roles', {
        params: { path: { orgId: account.organization.id, id: start.id } }, body: { version: start.version, grants },
      }));
    },
    onSuccess: async () => {
      await refresh();
      onClose();
    },
  });
  const isChanged = isAdministrator !== wasAdministrator || SITE_ROLES.some((role) => !isSame(choice[role], first[role]));
  const reload = () => {
    void refresh();
    onClose();
  };
  const given = new Set(start.grants.map(({ facilityId }) => facilityId));
  const options = locations
    .filter(({ id, kind, isActive }) => kind === 'Facility' && (isActive || given.has(id)) && isAllowedIn(account, 'AssignRoles', id))
    .map(({ id, name }) => ({ value: id, label: name }));
  return (
    // Escape must not throw a choice away. The purpose "required" would do that too, but it turns the form into an alert.
    <Dialog isOpen onOpenChange={() => !isChanged && onClose()} width={DIALOG_WIDTH} purpose="form">
      <UnsavedChanges isUnsaved={isChanged && !save.isPending && !save.isSuccess} />
      <Layout
        header={<DialogHeader title={t('members.editTitle', { name: start.displayName })} subtitle={t('members.editHelp')} />}
        content={(
          <LayoutContent>
            <VStack gap={4}>
              <ProblemBanner
                error={save.error}
                endContent={isConflict(save.error) ? <Button label={t('common.reload')} onClick={reload} /> : undefined}
              />
              {isAllowed(account, 'AssignRoles') && (
                <CheckboxInput
                  label={t('members.OrgAdmin')}
                  description={t('members.OrgAdminHelp')}
                  value={isAdministrator}
                  onChange={setIsAdministrator}
                />
              )}
              {SITE_ROLES.map((role) => (
                <MultiSelector
                  key={role}
                  label={t(`members.${role}`)}
                  description={t(`members.${role}Help`)}
                  placeholder={t('members.choose')}
                  options={options}
                  value={choice[role]}
                  onChange={(sites) => setChoice((current) => ({ ...current, [role]: sites }))}
                  triggerDisplay="labels"
                />
              ))}
            </VStack>
          </LayoutContent>
        )}
        footer={(
          <LayoutFooter hasDivider>
            <HStack gap={2} hAlign="end">
              <Button label={t('common.cancel')} onClick={onClose} />
              <Button label={t('common.save')} variant="primary" isLoading={save.isPending} onClick={() => save.mutate()} />
            </HStack>
          </LayoutFooter>
        )}
      />
    </Dialog>
  );
}
