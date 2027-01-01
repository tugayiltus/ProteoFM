import { Button } from '@astryxdesign/core/Button';
import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { sendOnce } from '../../api/sendOnce';
import { Done } from '../../shell/Done';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { ConfirmIdentity } from './ConfirmIdentity';
import { MAX_TEXT, useRefreshOwnDataRequests } from './personalData';

/** Asks the current organization to correct or to delete the own data. The request itself changes nothing. */
export function NewDataRequest() {
  const { t } = useTranslation();
  const { organization } = useSignedIn();
  const refresh = useRefreshOwnDataRequests();
  const [step, setStep] = useState<'write' | 'confirm' | 'sent'>('write');
  const form = useForm({
    initial: { kind: 'Correction', details: '' },
    required: ({ kind }) => (kind === 'Correction' ? ['details'] : []),
    submit: () => {
      setStep('confirm');
      return Promise.resolve();
    },
  });
  const kind = form.values.kind === 'Deletion' ? 'Deletion' : 'Correction';
  const details = form.values.details.trim() || null;
  return (
    <SettingsGroup title={t('personalData.ask')} help={t('personalData.askHelp', { name: organization.name })}>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      {step === 'sent' && <Done text={t('personalData.sent')} />}
      {step === 'confirm'
        ? (
          <ConfirmIdentity
            action={t('personalData.send')}
            onConfirm={async (confirmation) => {
              // The password is not part of what makes two requests the same.
              await sendOnce([organization.id, kind, details], (headers) => unwrap(api.POST('/api/v1/profile/data-requests', {
                body: { kind, details, confirmation }, headers,
              })));
              form.clear();
              setStep('sent');
              await refresh();
            }}
            onCancel={() => setStep('write')}
          />
        )
        : (
          <form {...form.formProps}>
            <VStack gap={4}>
              <RadioList {...form.field('kind')} label={t('personalData.kind')}>
                <RadioListItem value="Correction" label={t('personalData.Correction')} description={t('personalData.correctionHelp')} />
                <RadioListItem value="Deletion" label={t('personalData.Deletion')} description={t('personalData.deletionHelp')} />
              </RadioList>
              <TextArea {...form.field('details')} label={t('personalData.details')} maxLength={MAX_TEXT} />
              <HStack><Button label={t('personalData.send')} type="submit" variant="primary" /></HStack>
            </VStack>
          </form>
        )}
    </SettingsGroup>
  );
}
