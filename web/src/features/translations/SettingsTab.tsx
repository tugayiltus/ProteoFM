import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { CheckboxList, CheckboxListItem } from '@astryxdesign/core/CheckboxList';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isConflict } from '../../api/queries';
import { sendOnce } from '../../api/sendOnce';
import { LOCALES } from '../../i18n';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { limited } from '../procedures/textLimits';
import { LONGEST, useTranslationSettings, type TranslationSettings } from './translations';
import { useKeptStart } from './useKeptStart';

const NEVER = ['sensitive', 'marks', 'evidence', 'mails'] as const;

/** The form keeps texts only. */
const YES = 'true';
const written = (value: boolean) => String(value);
const listOf = (languages: string) => languages.split(',').filter((language) => language !== '');

function valuesOf(settings: TranslationSettings) {
  return {
    isOn: written(settings.isOn),
    sourceLanguage: settings.sourceLanguage,
    targetLanguages: settings.targetLanguages.join(','),
    provider: settings.provider as string,
    address: settings.address ?? '',
    key: '',
    removesKey: written(false),
    needsReview: written(settings.needsReview),
    sendsSensitive: written(settings.sendsSensitive),
  };
}

type Values = ReturnType<typeof valuesOf>;

/** No key keeps the stored one, an empty key removes it. */
const keyOf = ({ key, removesKey }: Values) => (removesKey === YES ? '' : key || null);

const mandatory = (values: Values): (keyof Values)[] => (
  values.isOn === YES ? ['sourceLanguage', 'targetLanguages', 'address'] : ['sourceLanguage']
);

function SettingsForm({ settings, newest, onSaved, onTake, onReload }: {
  /** What the form started with. */
  settings: TranslationSettings;
  newest: TranslationSettings;
  onSaved: () => void;
  onTake: (settings: TranslationSettings) => void;
  onReload: () => Promise<unknown>;
}) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const form = useForm({
    initial: valuesOf(settings),
    required: mandatory,
    submit: async (values) => {
      const body = {
        version: settings.version,
        isOn: values.isOn === YES,
        sourceLanguage: values.sourceLanguage,
        targetLanguages: listOf(values.targetLanguages),
        provider: settings.provider,
        address: values.address.trim() || null,
        key: keyOf(values),
        needsReview: values.needsReview === YES,
        sendsSensitive: values.sendsSensitive === YES,
      };
      await sendOnce(['translation settings', orgId, body], (headers) => (
        unwrap(api.PUT('/api/v1/orgs/{orgId}/settings/translations', { params: { path: { orgId } }, body, headers }))
      ));
      onSaved();
      await onReload();
    },
  });
  const { values, field, set } = form;
  const canTake = !form.isUnsaved && !form.isPending;
  useEffect(() => {
    if (canTake) {
      onTake(newest);
    }
  }, [canTake, newest, onTake]);
  const targets = field('targetLanguages');
  const box = (name: 'isOn' | 'removesKey' | 'needsReview' | 'sendsSensitive') => ({
    htmlName: name, value: values[name] === YES, onChange: (isChosen: boolean) => set(name, written(isChosen)),
  });
  return (
    <form {...form.formProps}>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <VStack gap={6}>
        <ProblemBanner
          error={form.error}
          endContent={isConflict(form.error) ? (
            <ConfirmButton label={t('common.reload')} question={t('translations.reloadQuestion')} onConfirm={onReload} />
          ) : undefined}
        />
        <Unconfirmed error={form.error} />
        <SettingsGroup title={t('translations.languages')} help={t('translations.languagesHelp')}>
          <CheckboxInput {...box('isOn')} label={t('translations.isOn')} />
          <Selector
            {...field('sourceLanguage')}
            label={t('translations.sourceLanguage')}
            description={t('translations.sourceHelp')}
            options={LOCALES.map((locale) => ({ value: locale, label: t(`language.${locale}`) }))}
            onChange={(language: string) => {
              set('sourceLanguage', language);
              set('targetLanguages', listOf(values.targetLanguages).filter((target) => target !== language).join(','));
            }}
          />
          <CheckboxList
            label={t('translations.targetLanguages')}
            isRequired={targets.isRequired}
            value={listOf(targets.value)}
            onChange={(languages) => set('targetLanguages', LOCALES.filter((locale) => languages.includes(locale)).join(','))}
            {...(targets.status && { status: targets.status })}
          >
            {LOCALES.filter((locale) => locale !== values.sourceLanguage).map((locale) => (
              <CheckboxListItem key={locale} value={locale} label={t(`language.${locale}`)} />
            ))}
          </CheckboxList>
        </SettingsGroup>
        <SettingsGroup title={t('translations.provider')} help={t('translations.providerHelp')}>
          <Selector
            {...field('provider')}
            label={t('translations.providerKind')}
            options={[{ value: settings.provider, label: settings.provider }]}
          />
          <TextInput
            {...limited(field('address'), LONGEST.address)}
            label={t('translations.address')} description={t('translations.addressHelp')} type="url" autoComplete="off"
          />
          {values.removesKey !== YES && (
            <TextInput
              {...limited(field('key'), LONGEST.key)}
              label={t('translations.key')} type="password" autoComplete="new-password"
              description={t(settings.hasKey ? 'translations.keyKept' : 'translations.keyHelp')}
            />
          )}
          {settings.hasKey && <CheckboxInput {...box('removesKey')} label={t('translations.removeKey')} />}
        </SettingsGroup>
        <SettingsGroup title={t('translations.review')} help={t('translations.reviewHelp')}>
          <CheckboxInput {...box('needsReview')} label={t('translations.needsReview')} />
        </SettingsGroup>
        <SettingsGroup title={t('translations.never')} help={t('translations.neverHelp')}>
          {NEVER.map((name) => <Text key={name}>{t(`translations.neverSent.${name}`)}</Text>)}
          <CheckboxInput {...box('sendsSensitive')} label={t('translations.sendsSensitive')} description={t('translations.sendsSensitiveHelp')} />
        </SettingsGroup>
        <HStack><Button label={t('common.save')} type="submit" variant="primary" isLoading={form.isPending} /></HStack>
      </VStack>
    </form>
  );
}

/** Whether, by whom and into which languages content is translated. */
export function SettingsTab() {
  const { t } = useTranslation();
  const [isSaved, setIsSaved] = useState(false);
  const query = useTranslationSettings();
  const { data, error } = query;
  const { start, take, reload } = useKeptStart(query);
  return (
    <>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {isSaved && <Done text={t('common.saved')} />}
      {data && !data.isOn && <Banner status="info" container="card" title={t('translations.off')} />}
      {/* The form starts again with the saved values. */}
      {start && data && (
        <SettingsForm key={start.version} settings={start} newest={data} onSaved={() => setIsSaved(true)} onTake={take} onReload={reload} />
      )}
    </>
  );
}
