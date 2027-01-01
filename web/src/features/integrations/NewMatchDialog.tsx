import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedSomewhere } from '../../api/session';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { PeoplePicker, type PersonItem } from '../members/PeoplePicker';
import { useAllConnections, useMatchPerson, useRefreshIntegrations } from './integrations';

/** Says which member a number of an outside system stands for. */
export function NewMatchDialog({ onSaved, onClose }: { onSaved: () => void; onClose: () => void }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const formId = useId();
  const match = useMatchPerson();
  const refresh = useRefreshIntegrations();
  const connections = useAllConnections();
  const [person, setPerson] = useState<PersonItem | null>(null);
  const form = useForm({
    initial: { sourceSystem: '', outsideId: '', membershipId: '' },
    required: ['sourceSystem', 'outsideId', 'membershipId'],
    submit: async ({ sourceSystem, outsideId, membershipId }) => {
      await match({ sourceSystem, outsideId: outsideId.trim(), membershipId });
      onSaved();
      onClose();
    },
  });
  const canChoose = isAllowedSomewhere(account, 'ViewMembers');
  // Two connections of one system share its numbers.
  const systems = [...new Set((connections.data ?? [])
    .filter(({ scopes, status }) => status !== 'Revoked' && scopes.includes('SendPeople'))
    .map(({ sourceSystem }) => sourceSystem))];
  const { status } = form.field('membershipId');
  return (
    <EditDialog
      title={t('integrations.people.add')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      onReload={() => void refresh()}
      onClose={onClose}
      {...(canChoose && systems.length > 0 && { form: formId })}
    >
      <ProblemBanner error={connections.error} />
      {connections.data && systems.length === 0 && <Text>{t('integrations.people.noSystem')}</Text>}
      {canChoose ? (
        <>
          <form id={formId} {...form.formProps}>
            <VStack gap={4}>
              <Selector
                {...form.field('sourceSystem')}
                label={t('integrations.system')}
                placeholder={t('common.choose')}
                options={systems.map((system) => ({ value: system, label: system }))}
              />
              <TextInput
                {...form.field('outsideId')}
                label={t('integrations.people.number')}
                description={t('integrations.people.numberHelp')}
                hasAutoCorrect={false}
              />
            </VStack>
          </form>
          <PeoplePicker
            label={t('members.person')}
            chosen={person ? [person] : []}
            onChange={([chosen]) => {
              setPerson(chosen ?? null);
              form.set('membershipId', chosen?.id ?? '');
            }}
            isSingle
            {...(status && { status })}
          />
        </>
      ) : <Text>{t('integrations.people.noMembers')}</Text>}
    </EditDialog>
  );
}
