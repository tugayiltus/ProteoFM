import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { useRefreshTeams, type TeamItem } from './teams';

interface Props {
  team: TeamItem | null;
  /** The sites where the person may add a team. */
  sites: { value: string; label: string }[];
  onClose: () => void;
}

/** The name of a team, and for a new one its site. A team never moves to another site. */
export function TeamDialog({ team, sites, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const refresh = useRefreshTeams();
  const formId = useId();
  // What the person saw stays the base, also when the list behind it is read again.
  const [start] = useState(team);
  const [initial] = useState({ facilityId: start?.facilityId ?? (sites.length === 1 ? sites[0]?.value ?? '' : ''), name: start?.name ?? '' });
  const form = useForm({
    initial,
    required: ['facilityId', 'name'],
    submit: async (values) => {
      const name = values.name.trim();
      await (start
        ? unwrap(api.PUT('/api/v1/orgs/{orgId}/teams/{id}', { params: { path: { orgId, id: start.id } }, body: { version: start.version, name } }))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/teams', { params: { path: { orgId } }, body: { facilityId: values.facilityId, name } })));
      await refresh();
      onClose();
    },
  });
  return (
    <EditDialog
      title={start ? t('departments.editTitle', { name: start.name }) : t('teams.add')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {!start && <Selector {...form.field('facilityId')} label={t('members.site')} options={sites} hasSearch />}
          <TextInput {...form.field('name')} label={t('locations.name')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
