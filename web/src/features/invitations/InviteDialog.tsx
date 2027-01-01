import { Banner } from '@astryxdesign/core/Banner';
import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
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
import { PhoneInput } from '../phones/PhoneInput';
import { useInvitationByPhone, useRefreshInvitations, type InvitationItem } from './invitations';

type Way = 'email' | 'phone';

const NO_ROLES = choiceOf([]);

interface Props { locations: readonly LocationItem[]; onSent: (receiver: Pick<InvitationItem, 'email' | 'phone'>) => void; onClose: () => void }

/** Invites one person with all roles that they will have. */
export function InviteDialog({ locations, onSent, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const refresh = useRefreshInvitations();
  const formId = useId();
  const offersPhone = useInvitationByPhone();
  const [way, setWay] = useState<Way>('email');
  const [choice, setChoice] = useState(NO_ROLES);
  const [isRoleMissing, setIsRoleMissing] = useState(false);
  const form = useForm({
    initial: { email: '', phone: '' },
    required: [way],
    submit: async (values) => {
      const grants = grantsOf(choice);
      if (grants.length === 0) {
        return;
      }

      // Only the way that is chosen counts, also when something stands in the other field.
      const receiver = way === 'phone' ? { email: '', phone: values.phone.trim() } : { email: values.email.trim() };
      const { email, phone } = await unwrap(api.POST('/api/v1/orgs/{orgId}/invitations', {
        params: { path: { orgId } }, body: { ...receiver, grants },
      }));
      await refresh();
      onSent({ email, phone });
    },
  });
  return (
    <EditDialog
      title={t('invitations.add')}
      subtitle={t(way === 'phone' ? 'invitations.addByPhoneHelp' : 'invitations.addHelp')}
      error={form.error}
      isUnsaved={form.isUnsaved || (!isSameChoice(choice, NO_ROLES) && !form.isPending)}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form
        id={formId}
        {...form.formProps}
        onSubmit={(event) => {
          // A missing role is told together with an empty address, not after it.
          setIsRoleMissing(grantsOf(choice).length === 0);
          form.formProps.onSubmit(event);
        }}
      >
        <VStack gap={4}>
          {offersPhone && (
            <RadioList
              label={t('invitations.by')}
              value={way}
              orientation="horizontal"
              onChange={(value) => setWay(value === 'phone' ? 'phone' : 'email')}
            >
              <RadioListItem value="email" label={t('invitations.byEmail')} />
              <RadioListItem value="phone" label={t('invitations.byPhone')} />
            </RadioList>
          )}
          {way === 'phone'
            ? <PhoneInput {...form.field('phone')} autoComplete="off" hasContacts />
            : <TextInput {...form.field('email')} label={t('invitations.address')} type="email" autoComplete="off" />}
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
