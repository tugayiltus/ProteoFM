import { NumberInput } from '@astryxdesign/core/NumberInput';
import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { isConflict } from '../../api/queries';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { ReloadButton } from '../../shell/ReloadButton';
import { SaveButton } from '../../shell/SaveButton';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useForm, type Form } from '../../shell/useForm';
import { useRefresh, type Connection, type Kind, type Settings } from './connections';
import { keepsSecret, requiredFields, SERVER_NAMES, toSettings, toValues, type SettingsField } from './settingsValues';

const BAD_REQUEST = 400;

export interface NewSettings { name: string; settings: Settings; secret: string | null }

interface Props {
  kind: Kind;
  connection?: Connection;
  isSaved?: boolean;
  onSave: (values: NewSettings) => Promise<unknown>;
  /** Tells whether the form holds something that is not saved. */
  onUnsavedChange?: (isUnsaved: boolean) => void;
}

type FieldsProps = Pick<Form<SettingsField>, 'field'>;

function OidcFields({ field }: FieldsProps) {
  const { t } = useTranslation();
  return (
    <>
      <TextInput {...field('issuer')} label={t('providers.issuer')} type="url" />
      <TextInput {...field('clientId')} label={t('providers.clientId')} autoComplete="off" />
    </>
  );
}

function LdapFields({ field }: FieldsProps) {
  const { t } = useTranslation();
  return (
    <>
      <TextArea {...field('servers')} label={t('providers.servers')} description={t('providers.serversHelp')} hasSpellCheck={false} />
      <RadioList {...field('security')} label={t('providers.securityMode')}>
        <RadioListItem value="Ldaps" label={t('providers.Ldaps')} />
        <RadioListItem value="StartTls" label={t('providers.StartTls')} />
      </RadioList>
      <TextInput {...field('bindDn')} label={t('providers.bindDn')} autoComplete="off" />
      <TextInput {...field('baseDn')} label={t('providers.baseDn')} autoComplete="off" />
      <TextInput {...field('loginAttribute')} label={t('providers.loginAttribute')} autoComplete="off" />
      <RadioList {...field('subjectAttribute')} label={t('providers.subjectAttribute')}>
        <RadioListItem value="EntryUuid" label={t('providers.EntryUuid')} />
        <RadioListItem value="ObjectGuid" label={t('providers.ObjectGuid')} />
      </RadioList>
    </>
  );
}

/** The settings of a new or an existing connection. A stored secret is never shown, only that there is one. */
export function SettingsForm({ kind, connection, isSaved = false, onSave, onUnsavedChange }: Props) {
  const { t } = useTranslation();
  const refresh = useRefresh();
  // The field keeps a text that is no number to itself, so the form would send the value before it.
  const hasWrongMinutes = useRef(false);
  const form = useForm({
    initial: toValues(connection),
    required: (values) => requiredFields(kind, values, connection),
    serverNames: SERVER_NAMES,
    submit: async (values) => {
      if (hasWrongMinutes.current) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', { 'settings.sessionMinutes': ['invalid'] });
      }

      await onSave({ name: values.name.trim(), settings: toSettings(kind, values), secret: values.secret || null });
    },
  });
  const { isUnsaved } = form;
  useEffect(() => onUnsavedChange?.(isUnsaved), [isUnsaved, onUnsavedChange]);
  const [followed, setFollowed] = useState(kind);
  if (followed !== kind) {
    // The name and the other entries stay. The secret belongs to the kind before.
    setFollowed(kind);
    form.set('secret', '');
  }
  const { value: minutes, ...minutesField } = form.field('sessionMinutes');
  return (
    <form {...form.formProps}>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <VStack gap={4}>
        <ProblemBanner
          error={form.error}
          endContent={isConflict(form.error) && <ReloadButton isUnsaved={form.isUnsaved} onReload={() => void refresh()} />}
        />
        <TextInput {...form.field('name')} label={t('providers.name')} autoComplete="off" />
        {kind === 'Oidc' ? <OidcFields field={form.field} /> : <LdapFields field={form.field} />}
        <TextInput
          {...form.field('secret')}
          label={t(kind === 'Oidc' ? 'providers.clientSecret' : 'providers.bindPassword')}
          {...(connection && { description: t(keepsSecret(form.values, connection) ? 'providers.secretKept' : 'providers.secretNew') })}
          type="password"
          autoComplete="off"
        />
        <NumberInput
          {...minutesField}
          label={t('providers.sessionMinutes')}
          description={t('providers.sessionMinutesHelp')}
          value={minutes === '' ? null : Number(minutes)}
          onChange={(value) => form.set('sessionMinutes', value?.toString() ?? '')}
          onEntryErrorChange={(error) => {
            hasWrongMinutes.current = error !== null;
          }}
          min={1}
          isIntegerOnly
          hasClear
        />
        <SaveButton isPending={form.isPending} isSaved={isSaved && !form.isPending && !form.isUnsaved} />
      </VStack>
    </form>
  );
}
