import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { CheckboxList, CheckboxListItem } from '@astryxdesign/core/CheckboxList';
import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { joined, listOf } from '../vendors/choices';
import { TOLD_EVENTS, useChangeWebhook, useRefreshIntegrations, type ConnectorItem } from './integrations';

const YES = 'yes';

interface Props {
  connection: ConnectorItem;
  /** With the new secret, when the server made one. */
  onSaved: (secret: string | null) => void;
  onClose: () => void;
}

/** Where the messages go and what they tell. The server signs them with a secret that it shows once. */
export function WebhookDialog({ connection, onSaved, onClose }: Props) {
  const { t } = useTranslation();
  const change = useChangeWebhook();
  const refresh = useRefreshIntegrations();
  const formId = useId();
  const [{ id, name, version, webhookAddress, webhookEvents }] = useState(connection);
  const form = useForm({
    initial: { address: webhookAddress ?? '', events: joined(webhookEvents), newSecret: '' },
    required: ['address', 'events'],
    // The secret goes to the page only. What a form returns would stay in the cache of its requests.
    submit: async ({ address, events, newSecret }) => {
      const chosen = listOf(events);
      const { secret } = await change(id, {
        version, address: address.trim(), events: TOLD_EVENTS.filter((event) => chosen.includes(event)), newSecret: newSecret === YES,
      });
      onSaved(secret);
      await refresh();
    },
  });
  const events = form.field('events');
  // A new address gets a new secret anyway.
  const canRenew = webhookAddress !== null && form.values.address.trim() === webhookAddress;
  return (
    <EditDialog
      title={t(webhookAddress === null ? 'integrations.webhook.set' : 'integrations.webhook.change')}
      subtitle={name}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TextInput
            {...form.field('address')}
            label={t('integrations.webhook.address')}
            description={t('integrations.webhook.addressHelp')}
            type="url"
            autoComplete="off"
            hasSpellCheck={false}
          />
          <CheckboxList
            label={t('integrations.webhook.events')}
            value={listOf(events.value)}
            onChange={(next) => events.onChange(joined(next))}
            isRequired
            {...(events.status && { status: events.status })}
          >
            {TOLD_EVENTS.map((event) => <CheckboxListItem key={event} value={event} label={t(`integrations.events.${event}`)} />)}
          </CheckboxList>
          {canRenew && (
            <CheckboxInput
              label={t('integrations.webhook.newSecret')}
              description={t('integrations.webhook.newSecretHelp')}
              value={form.values.newSecret === YES}
              onChange={(isChosen) => form.set('newSecret', isChosen ? YES : '')}
            />
          )}
        </VStack>
      </form>
    </EditDialog>
  );
}
