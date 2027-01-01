import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isConflict } from '../../api/queries';
import { sendOnce } from '../../api/sendOnce';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { ReloadButton } from '../../shell/ReloadButton';
import { SaveButton } from '../../shell/SaveButton';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { insightRoot } from '../insights/insights';
import { MANUALS_ADDRESS } from '../manuals/manuals';
import { limited } from '../procedures/textLimits';
import { LONGEST, SERVERS, settingsKey, useAssistanceSettings, type AssistanceSettings, type ServerName } from './assistance';

/** The form keeps texts only. */
const YES = 'true';
const written = (value: boolean) => String(value);

const valuesOf = ({ transcription, drafting, explains, suggestsSteps, sendsSensitive }: AssistanceSettings) => ({
  'transcription.isOn': written(transcription.isOn),
  'transcription.address': transcription.address ?? '',
  'transcription.key': '',
  'transcription.removesKey': written(false),
  'drafting.isOn': written(drafting.isOn),
  'drafting.address': drafting.address ?? '',
  'drafting.key': '',
  'drafting.removesKey': written(false),
  explains: written(explains),
  suggestsSteps: written(suggestsSteps),
  sendsSensitive: written(sendsSensitive),
});

type Values = ReturnType<typeof valuesOf>;
type SwitchName = 'explains' | 'suggestsSteps' | 'sendsSensitive' | `${ServerName}.${'isOn' | 'removesKey'}`;

/** No key keeps the stored one, an empty key removes it. */
const serverOf = (values: Values, server: ServerName) => ({
  isOn: values[`${server}.isOn`] === YES,
  address: values[`${server}.address`].trim() || null,
  key: values[`${server}.removesKey`] === YES ? '' : values[`${server}.key`] || null,
});

/** Explanations and steps from manuals come from the server for drafts, also while that one drafts no work. */
const isNeeded = (values: Values, server: ServerName) => (
  values[`${server}.isOn`] === YES || (server === 'drafting' && (values.explains === YES || values.suggestsSteps === YES))
);
const mandatory = (values: Values) => (
  SERVERS.filter((server) => isNeeded(values, server)).map((server) => `${server}.address` as const)
);

/** The words must stay true when the server gets no sources of suggestions, but facts to explain or a manual. */
const sentenceOf = (server: ServerName, { [server]: { isOn }, explains, suggestsSteps }: AssistanceSettings) => {
  if (isOn) {
    return `assistance.${server}.isOn` as const;
  }
  return server === 'drafting' && explains && !suggestsSteps ? 'assistance.drafting.onlyExplains' : `assistance.${server}.isOff` as const;
};

/** Says in words whether a kind of help is on, and what that means for the data. */
function Status({ isOn, text }: { isOn: boolean; text: string }) {
  const { t } = useTranslation();
  return (
    <HStack gap={2} vAlign="center" wrap="wrap">
      <Badge variant={isOn ? 'success' : 'neutral'} label={t(isOn ? 'assistance.on' : 'assistance.off')} />
      <Text>{text}</Text>
    </HStack>
  );
}

function SettingsForm({ settings, onSaved }: { settings: AssistanceSettings; onSaved: () => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const client = useQueryClient();
  // The pages that offer explanations keep what they know about the switch for a while.
  const refresh = () => Promise.all([
    client.invalidateQueries({ queryKey: settingsKey(orgId) }), client.invalidateQueries({ queryKey: insightRoot(orgId) }),
  ]);
  const form = useForm({
    initial: valuesOf(settings),
    required: mandatory,
    submit: async (values) => {
      const body = {
        version: settings.version,
        transcription: serverOf(values, 'transcription'),
        drafting: serverOf(values, 'drafting'),
        explains: values.explains === YES,
        suggestsSteps: values.suggestsSteps === YES,
        sendsSensitive: values.sendsSensitive === YES,
      };
      await sendOnce(['assistance settings', orgId, body], (headers) => (
        unwrap(api.PUT('/api/v1/orgs/{orgId}/settings/assistance', { params: { path: { orgId } }, body, headers }))
      ));
      onSaved();
      await refresh();
    },
  });
  const { values, field, set } = form;
  const box = (name: SwitchName) => ({
    htmlName: name, value: values[name] === YES, onChange: (isChosen: boolean) => set(name, written(isChosen)),
  });
  return (
    <form {...form.formProps}>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <VStack gap={6}>
        <ProblemBanner
          error={form.error}
          endContent={isConflict(form.error) ? <ReloadButton isUnsaved={form.isUnsaved} onReload={() => void refresh()} /> : undefined}
        />
        <Unconfirmed error={form.error} />
        {SERVERS.map((server) => {
          const { isOn, hasKey } = settings[server];
          return (
            <SettingsGroup key={server} title={t(`assistance.${server}.title`)} help={t(`assistance.${server}.help`)}>
              <Status isOn={isOn} text={t(sentenceOf(server, settings))} />
              <CheckboxInput {...box(`${server}.isOn`)} label={t(`assistance.${server}.turnOn`)} />
              <TextInput
                {...limited(field(`${server}.address`), LONGEST.address)}
                label={t(`assistance.${server}.address`)} description={t('assistance.addressHelp')} type="url" autoComplete="off"
              />
              {values[`${server}.removesKey`] !== YES && (
                <TextInput
                  {...limited(field(`${server}.key`), LONGEST.key)}
                  label={t(`assistance.${server}.key`)} type="password" autoComplete="new-password"
                  description={t(hasKey ? 'assistance.keyKept' : 'assistance.keyHelp')}
                />
              )}
              {hasKey && <CheckboxInput {...box(`${server}.removesKey`)} label={t(`assistance.${server}.removeKey`)} />}
            </SettingsGroup>
          );
        })}
        <SettingsGroup title={t('assistance.explaining.title')} help={t('assistance.explaining.help')}>
          <Status isOn={settings.explains} text={t(settings.explains ? 'assistance.explaining.isOn' : 'assistance.explaining.isOff')} />
          <CheckboxInput {...box('explains')} label={t('assistance.explaining.turnOn')} description={t('assistance.explaining.turnOnHelp')} />
        </SettingsGroup>
        <SettingsGroup title={t('assistance.steps.title')} help={t('assistance.steps.help')}>
          <Status isOn={settings.suggestsSteps} text={t(settings.suggestsSteps ? 'assistance.steps.isOn' : 'assistance.steps.isOff')} />
          <CheckboxInput {...box('suggestsSteps')} label={t('assistance.steps.turnOn')} />
          <Link href={MANUALS_ADDRESS}>{t('manuals.all')}</Link>
        </SettingsGroup>
        <SettingsGroup title={t('assistance.leaves')} help={t('assistance.leavesHelp')}>
          <Text>{t('assistance.leavesRecording')}</Text>
          <Text>{t('assistance.leavesDraft')}</Text>
          <Text>{t('assistance.leavesExplanation')}</Text>
          <Text>{t('assistance.leavesManual')}</Text>
          <CheckboxInput {...box('sendsSensitive')} label={t('assistance.sendsSensitive')} description={t('assistance.sendsSensitiveHelp')} />
        </SettingsGroup>
        <SaveButton isPending={form.isPending} isSaved={isSaved && !form.isPending && !form.isUnsaved} />
      </VStack>
    </form>
  );
}

/** Which servers may write down recordings, draft work and explain data, and what they get. */
export default function SettingsPage() {
  const { t } = useTranslation();
  const [isSaved, setIsSaved] = useState(false);
  const { data, error } = useAssistanceSettings();
  return (
    <Page title={t('assistance.title')}>
      <Text>{t('assistance.help')}</Text>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {/* The form starts again with the saved values, also after somebody else has changed them. */}
      {data && <SettingsForm key={data.version} settings={data} isSaved={isSaved} onSaved={() => setIsSaved(true)} />}
    </Page>
  );
}
