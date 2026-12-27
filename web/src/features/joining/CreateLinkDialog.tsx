import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { useNumberEntries } from '../fieldRules/useNumberEntries';
import { LINK_ROLES, useRefreshJoining, type CreatedJoinLink } from './joining';

/** The limits of the server. */
const MAX_DAYS = 90;
const MAX_USES = 1000;
const USUAL_DAYS = '7';
const USUAL_USES = '20';

interface Props {
  /** The sites where the person may give roles. */
  sites: { value: string; label: string }[];
  onCreated: (created: CreatedJoinLink) => void;
  onClose: () => void;
}

export function CreateLinkDialog({ sites, onCreated, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const refresh = useRefreshJoining();
  const formId = useId();
  const { watch, requireReadable } = useNumberEntries();
  const form = useForm({
    initial: { facilityId: sites.length === 1 ? sites[0]?.value ?? '' : '', role: '', validDays: USUAL_DAYS, maxUses: USUAL_USES },
    required: ['facilityId', 'role'],
    submit: async (values) => {
      requireReadable();
      const role = LINK_ROLES.find((name) => name === values.role) ?? 'Requester';
      const created = await unwrap(api.POST('/api/v1/orgs/{orgId}/join-links', {
        params: { path: { orgId } },
        body: { facilityId: values.facilityId, role, validDays: Number(values.validDays), maxUses: Number(values.maxUses) },
      }));
      onCreated(created);
      await refresh();
    },
  });
  const number = (name: 'validDays' | 'maxUses', max: number) => ({
    ...form.field(name),
    value: Number(form.values[name]),
    onChange: (value: number) => form.set(name, String(value)),
    onEntryErrorChange: watch(name),
    min: 1,
    max,
    isIntegerOnly: true,
  });
  return (
    <EditDialog
      title={t('join.addLink')}
      subtitle={t('join.addLinkHelp')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Selector {...form.field('facilityId')} label={t('members.site')} options={sites} hasSearch />
          <Selector
            {...form.field('role')}
            label={t('join.role')}
            options={LINK_ROLES.map((value) => ({ value, label: t(`members.${value}`) }))}
          />
          <NumberInput {...number('validDays', MAX_DAYS)} label={t('join.validDays')} units={t('join.days')} />
          <NumberInput {...number('maxUses', MAX_USES)} label={t('join.maxUses')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
