import { Banner } from '@astryxdesign/core/Banner';
import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import type { LocationItem } from '../locations/locations';
import { RoleFields } from '../members/RoleFields';
import { choiceOf, grantsOf, isSameChoice } from '../members/roleChoice';
import { useRefreshInvitations } from './invitations';

const NO_ROLES = choiceOf([]);

interface Props { locations: readonly LocationItem[]; onSent: (email: string) => void; onClose: () => void }

/** Invites one person with all roles that they will have. */
export function InviteDialog({ locations, onSent, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const refresh = useRefreshInvitations();
  const formId = useId();
  const [choice, setChoice] = useState(NO_ROLES);
  const [isRoleMissing, setIsRoleMissing] = useState(false);
  const form = useForm({
    initial: { email: '' },
    required: ['email'],
    submit: async (values) => {
      const grants = grantsOf(choice);
      setIsRoleMissing(grants.length === 0);
      if (grants.length === 0) {
        return;
      }

      const email = values.email.trim();
      await unwrap(api.POST('/api/v1/orgs/{orgId}/invitations', { params: { path: { orgId } }, body: { email, grants } }));
      await refresh();
      onSent(email);
    },
  });
  return (
    <EditDialog
      title={t('invitations.add')}
      subtitle={t('invitations.addHelp')}
      error={form.error}
      isUnsaved={form.isUnsaved || (!isSameChoice(choice, NO_ROLES) && !form.isPending)}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TextInput {...form.field('email')} label={t('invitations.address')} type="email" autoComplete="off" />
          {isRoleMissing && <Banner role="alert" status="error" container="card" title={t('invitations.chooseRole')} />}
          <RoleFields
            locations={locations}
            choice={choice}
            onChange={(next) => {
              setChoice(next);
              setIsRoleMissing(false);
            }}
          />
        </VStack>
      </form>
    </EditDialog>
  );
}
