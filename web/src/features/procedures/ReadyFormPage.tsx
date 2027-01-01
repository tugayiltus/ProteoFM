import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useSignedIn } from '../../shell/useSignedIn';
import { typeName } from '../workCatalog/workCatalog';
import { CopyReadyFormDialog } from './CopyReadyFormDialog';
import { FormLanguage } from './FormLanguage';
import { PhoneForm } from './PhoneForm';
import { typeOf, type Definition } from './definition';
import { languageOf, READY_FORMS_ADDRESS, useReadyForm, useRefreshReadyForms, type ReadyForm } from './gallery';
import { Sector } from './labels';
import { canWriteProcedures } from './procedures';

function Details({ form, language }: { form: ReadyForm; language: string }) {
  const { t } = useTranslation();
  return (
    <VStack gap={3}>
      <Text><span lang={language}>{form.description}</span></Text>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('procedures.origin')}>{t('procedures.shipped')}</MetadataListItem>
        <MetadataListItem label={t('locations.code')}>{form.code}</MetadataListItem>
        <MetadataListItem label={t('procedures.version')}>{form.version}</MetadataListItem>
        <MetadataListItem label={t('procedures.sector')}>
          <Sector procedure={{ sector: form.sector, subSector: form.subSector.name }} language={language} />
        </MetadataListItem>
        <MetadataListItem label={t('procedures.equipmentKind')}><span lang={language}>{form.equipmentKind.name}</span></MetadataListItem>
        <MetadataListItem label={t('approvals.workType')}>{typeName(t, { key: form.workKind, name: null })}</MetadataListItem>
      </MetadataList>
    </VStack>
  );
}

/** Everything that the form asks, also what the preview shows only after certain answers. */
function Contents({ definition, language }: { definition: Definition; language: string }) {
  const { t } = useTranslation();
  const id = useId();
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('procedures.formContents')}</Heading>
      {definition.sections.map((section) => (
        <VStack key={section.id} gap={2}>
          <Heading level={4} accessibilityLevel={3} id={`${id}${section.id}`}><span lang={language}>{section.title}</span></Heading>
          <List aria-labelledby={`${id}${section.id}`}>
            {section.fields.map((field) => (
              <ListItem key={field.id} label={<span lang={language}>{field.label}</span>} description={<Text type="supporting">{t(`procedures.type.${typeOf(field)}`)}</Text>} />
            ))}
          </List>
        </VStack>
      ))}
    </VStack>
  );
}

/** One ready form with its preview. Whoever writes the library can copy it. */
export default function ReadyFormPage() {
  const { t, i18n } = useTranslation();
  const { code = '' } = useParams();
  const address = useAddressFilter();
  const language = languageOf(address.text('language'), i18n.language);
  const canWrite = canWriteProcedures(useSignedIn());
  const { data, error } = useReadyForm(code, language);
  const refresh = useRefreshReadyForms();
  const [round, setRound] = useState(0);
  const [isCopying, setIsCopying] = useState(false);
  /** The version that was out of date when the person wanted to copy it. */
  const [outdated, setOutdated] = useState<number | null>(null);
  const form = data?.form;
  return (
    <Page
      title={form?.title ?? t('procedures.readyForm')}
      language={data?.language}
      actions={(
        <>
          {canWrite && form && <Button label={t('procedures.copyToLibrary')} variant="primary" onClick={() => setIsCopying(true)} />}
          <Link href={address.carryTo(READY_FORMS_ADDRESS, { language })}>{t('procedures.toReadyForms')}</Link>
        </>
      )}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && form && (
        <>
          {outdated !== null && form.version !== outdated && (
            <Banner role="status" status="info" container="card" title={t('procedures.newerForm', { number: form.version })} />
          )}
          <FormLanguage value={language} onChange={(value) => address.changeAll({ language: value, page: address.text('page') })} />
          <Details form={form} language={data.language} />
          <Contents definition={data.definition} language={data.language} />
          <VStack gap={3}>
            <Heading level={3} accessibilityLevel={2}>{t('procedures.preview')}</Heading>
            <Text type="supporting" color="secondary">{t('procedures.previewVersionHelp', { number: form.version })}</Text>
            <PhoneForm
              key={`${form.code} ${form.version} ${round}`}
              tried={{ readyForm: form.code, version: form.version }}
              title={{ text: form.title, lang: data.language }}
              definition={data.definition}
              files={[]}
              read={(_partId, _name, text) => ({ text, lang: data.language })}
              onRestart={() => setRound((last) => last + 1)}
            />
          </VStack>
          {isCopying && (
            <CopyReadyFormDialog
              form={form}
              language={language}
              onReload={(version) => {
                setOutdated(version);
                void refresh();
              }}
              onClose={() => setIsCopying(false)}
            />
          )}
        </>
      )}
    </Page>
  );
}
