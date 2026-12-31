import { Banner } from '@astryxdesign/core/Banner';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { KEY_DAYS, USUAL_KEY_DAYS, useRefreshIntegrations, type ConnectorItem, type IssuedKey } from './integrations';

interface Props {
  connection: ConnectorItem;
  onReplaced: (issued: IssuedKey) => void;
  onClose: () => void;
}

/** Names the effect before it makes a new key, because the old one stops at that moment. */
export function ReplaceKeyDialog({ connection, onReplaced, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefreshIntegrations();
  const formId = useId();
  const [{ id, name, version }] = useState(connection);
  const form = useForm({
    initial: { validDays: USUAL_KEY_DAYS },
    required: ['validDays'],
    // The key goes to the page only. What a form returns would stay in the cache of its requests.
    submit: async ({ validDays }) => {
      onReplaced(await unwrap(api.POST('/api/v1/orgs/{orgId}/integrations/connectors/{id}/key', {
        params: { path: { orgId, id } }, body: { version, validDays: Number(validDays) },
      })));
      await refresh();
    },
  });
  return (
    <EditDialog
      title={t('integrations.replaceKey')}
      subtitle={name}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('integrations.replaceKey')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Banner status="warning" container="card" title={t('integrations.replaceKeyEffect')} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Selector
            {...form.field('validDays')}
            label={t('integrations.validity')}
            options={KEY_DAYS.map((count) => ({ value: String(count), label: t('guests.days', { count }) }))}
          />
        </VStack>
      </form>
    </EditDialog>
  );
}
