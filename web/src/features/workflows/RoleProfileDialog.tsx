import { Banner } from '@astryxdesign/core/Banner';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { useRefreshRoleProfiles, type RoleProfile } from './workflows';

type Permission = components['schemas']['Permission'];

const INVALID = 400;
const YES = 'yes';
const PERMISSIONS = 'permissions';

interface Props {
  /** The role to change, or null for a new one. */
  source: RoleProfile | null;
  /** The permissions that the person has in the whole organization. */
  offered: readonly Permission[];
  onClose: () => void;
}

/** The name of an own role and the permissions that it gives. */
export function RoleProfileDialog({ source, offered, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefreshRoleProfiles();
  const formId = useId();
  // What the person saw stays the base, also when the list behind it is read again.
  const [start] = useState(source);
  const [choices] = useState(() => [...new Set([...offered, ...start?.permissions ?? []])]);
  const form = useForm<string>({
    initial: {
      name: start?.name ?? '',
      isActive: start?.isActive ?? true ? YES : '',
      ...Object.fromEntries(choices.map((permission) => [permission, start?.permissions.includes(permission) ? YES : ''])),
    },
    required: ['name'],
    submit: async (values) => {
      const permissions = choices.filter((permission) => values[permission] === YES);
      if (permissions.length === 0) {
        throw new ApiError(INVALID, 'validation.failed', { [PERMISSIONS]: ['required'] });
      }

      const name = (values.name ?? '').trim();
      await (start
        ? unwrap(api.PUT('/api/v1/orgs/{orgId}/role-profiles/{id}', {
          params: { path: { orgId, id: start.id } }, body: { name, permissions, isActive: values.isActive === YES, version: start.version },
        }))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/role-profiles', { params: { path: { orgId } }, body: { name, permissions } })));
      await refresh();
      onClose();
    },
  });
  const isMissing = form.error instanceof ApiError && PERMISSIONS in form.error.fields && !choices.some((permission) => form.values[permission] === YES);
  return (
    <EditDialog
      title={start ? t('workflows.roles.editTitle', { name: start.name }) : t('workflows.roles.add')}
      {...(start && { subtitle: t('workflows.roles.editHelp') })}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TextInput {...form.field('name')} label={t('workflows.roles.name')} />
          {start && (
            <CheckboxInput
              label={t('workflows.roles.active')}
              description={t('workflows.roles.activeHelp')}
              value={form.values.isActive === YES}
              onChange={(value) => form.set('isActive', value ? YES : '')}
            />
          )}
          <VStack gap={2} role="group" aria-label={t('workflows.roles.permissions')} {...(isMissing && { 'data-invalid': '' })}>
            <Text weight="semibold">{t('workflows.roles.permissions')}</Text>
            <Text type="supporting" color="secondary">{t('workflows.roles.permissionsHelp')}</Text>
            {isMissing && <Banner role="alert" status="error" container="card" title={t('workflows.roles.missing')} />}
            {choices.map((permission) => (
              <CheckboxInput
                key={permission}
                label={t(`workflows.roles.permission.${permission}`)}
                value={form.values[permission] === YES}
                onChange={(value) => form.set(permission, value ? YES : '')}
              />
            ))}
          </VStack>
        </VStack>
      </form>
    </EditDialog>
  );
}
