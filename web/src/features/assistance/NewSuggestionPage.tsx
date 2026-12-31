import { Button } from '@astryxdesign/core/Button';
import { FileInput } from '@astryxdesign/core/FileInput';
import { Link } from '@astryxdesign/core/Link';
import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { isAllowedIn, isAllowedSomewhere } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { namedOption } from '../../shell/samples';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { AssetPicker } from '../assets/RecordPicker';
import { oneOf, useOrgId, type Entry } from '../assets/assets';
import { fileBody, IMAGE_TYPES, MAX_FILE_SIZE } from '../files/files';
import { useLocationTree, type LocationItem } from '../locations/locations';
import { RequestCategoryPicker } from '../workCatalog/CatalogPickers';
import { RecordedWordsField } from './RecordedWordsField';
import { useRecordedWords, withWords } from './recording';
import { SUGGESTIONS_ADDRESS, useStartSuggestion } from './suggestions';

/** What a person can bring along. Findings and alarms start a suggestion on their own pages. */
const SOURCES = ['Text', 'Recording', 'Picture'] as const;
type Source = (typeof SOURCES)[number];
const BAD_REQUEST = 400;

function NewSuggestion({ tree }: { tree: LocationItem[] }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const account = useSignedIn();
  const start = useStartSuggestion();
  const words = useRecordedWords();
  const [source, setSource] = useState<Source>('Text');
  const [category, setCategory] = useState<Entry | null>(null);
  const [asset, setAsset] = useState<Entry | null>(null);
  const [picture, setPicture] = useState<File | null>(null);
  // A picture that has arrived is not sent again when the rest has to be tried again.
  const sentPicture = useRef<{ file: File; id: string } | null>(null);
  const sites = tree.filter(({ id, kind, isActive }) => kind === 'Facility' && isActive && isAllowedIn(account, 'ManageWorkOrders', id));
  // Files belong to requests, so only a person who may ask for work can add one.
  const sources = isAllowedSomewhere(account, 'CreateRequests') ? SOURCES : SOURCES.slice(0, 1);
  const missing = (name: string) => new ApiError(BAD_REQUEST, 'validation.failed', { [name]: ['required'] });

  const sendPicture = async (file: File) => {
    if (sentPicture.current?.file !== file) {
      const { id } = await unwrap(api.POST('/api/v1/orgs/{orgId}/request-catalog/files', {
        params: { path: { orgId }, query: { name: file.name } }, ...fileBody(file),
      }));
      sentPicture.current = { file, id };
    }

    return sentPicture.current.id;
  };
  const form = useForm({
    initial: { facilityId: sites.length === 1 ? sites[0]?.id ?? '' : '', categoryId: '', assetId: '', text: '', sourceId: '' },
    required: ['facilityId'],
    submit: async (values) => {
      const text = values.text.trim();
      if (source !== 'Picture' && !text) {
        throw missing('text');
      }

      if ((source === 'Picture' && !picture) || (source === 'Recording' && !words.sound)) {
        throw missing('sourceId');
      }

      const about = { facilityId: values.facilityId, categoryId: values.categoryId || null, assetId: values.assetId || null };
      if (source === 'Recording') {
        const id = await words.keep(values.categoryId || null);
        if (id !== null) {
          await words.correct(id, text);
        }

        await start({ kind: source, ...about, sourceId: id }, { replace: true });
      } else {
        const sourceId = source === 'Picture' && picture ? await sendPicture(picture) : null;
        await start({ kind: source, ...about, text: text || null, sourceId }, { replace: true });
      }
    },
  });
  const site = form.values.facilityId;
  const changeSite = (value: string) => {
    form.set('facilityId', value);
    form.set('assetId', '');
    setAsset(null);
  };
  const textField = form.field('text');
  const isFilled = form.isUnsaved || (!form.isPending && (words.sound !== null || picture !== null));
  return (
    <>
      <UnsavedChanges isUnsaved={isFilled} />
      <ProblemBanner
        error={form.error}
        {...(source === 'Recording' && !words.sound && { texts: { 'validation.failed': t('suggestions.recordingMissing') } })}
      />
      <form {...form.formProps}>
        <VStack gap={6}>
          <SettingsGroup title={t('requests.where')} help={t('suggestions.whereHelp')}>
            <Selector
              {...form.field('facilityId')}
              label={t('members.site')} placeholder={t('common.choose')}
              options={sites.map((item) => namedOption(t, item))} onChange={changeSite} hasSearch
            />
            {site && (
              <AssetPicker
                label={t('requests.asset')} placeholder={t('suggestions.assetUnknown')} site={site} value={asset}
                onChange={(next) => {
                  setAsset(next);
                  form.set('assetId', next?.id ?? '');
                }}
                status={form.field('assetId').status}
              />
            )}
            <RequestCategoryPicker
              value={category}
              onChange={(next) => {
                setCategory(next);
                form.set('categoryId', next?.id ?? '');
              }}
              status={form.field('categoryId').status}
              isRequired={false}
            />
          </SettingsGroup>
          <SettingsGroup title={t('suggestions.source')} help={t('suggestions.sourceHelp')}>
            {sources.length > 1 && (
              <RadioList label={t('suggestions.from')} value={source} onChange={(value) => setSource(oneOf(SOURCES, value) ?? 'Text')}>
                {sources.map((value) => <RadioListItem key={value} value={value} label={t(`suggestions.kinds.${value}`)} />)}
              </RadioList>
            )}
            {source === 'Recording' && (
              <RecordedWordsField
                words={words} categoryId={form.values.categoryId || null} needsCategory
                onWords={(text) => form.set('text', withWords(form.values.text, text))}
              />
            )}
            {source === 'Picture' && (
              <FileInput
                status={form.field('sourceId').status}
                label={t('suggestions.picture')} description={t('suggestions.pictureHelp')} accept={IMAGE_TYPES} maxSize={MAX_FILE_SIZE}
                value={picture} onChange={(chosen) => setPicture(Array.isArray(chosen) ? chosen[0] ?? null : chosen)}
              />
            )}
            <TextArea {...textField} label={t(source === 'Picture' ? 'suggestions.pictureText' : 'suggestions.text')} />
          </SettingsGroup>
          <HStack>
            <Button type="submit" variant="primary" label={t('suggestions.start')} isLoading={form.isPending} />
          </HStack>
        </VStack>
      </form>
    </>
  );
}

/** Gives the machine something to draft work from. Nothing is planned before a person approves the draft. */
export default function NewSuggestionPage() {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const { data, error } = useLocationTree();
  return (
    <Page title={t('suggestions.new')} actions={<Link href={SUGGESTIONS_ADDRESS}>{t('suggestions.all')}</Link>}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <NewSuggestion key={orgId} tree={data} />}
    </Page>
  );
}
