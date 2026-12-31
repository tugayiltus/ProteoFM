import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { ApiError } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useCreateOnce } from '../../shell/useCreateOnce';
import { useForm } from '../../shell/useForm';
import { type Entry } from '../assets/assets';
import { RecordedWordsField } from '../assistance/RecordedWordsField';
import { withWords, type RecordedWords } from '../assistance/recording';
import { CreationConditions } from '../fieldRules/CreationConditions';
import { useCreationConditions } from '../fieldRules/creation';
import { RequestCategoryPicker } from '../workCatalog/CatalogPickers';
import { RequestPlace } from './RequestPlace';
import { useCategoriesWithoutService } from './catalog';
import { whereOf, type Draft } from './place';
import { requestAddress, SUBJECTS, useRefreshRequests } from './requests';

const NEEDS_SERVICE = 'request_definition.required';

interface Props {
  draft: Draft;
  words: RecordedWords;
  /** With a catalog this form is only for the categories that have no service. */
  isCatalogOn: boolean;
  onServices: (draft: Draft) => void;
}

/** A request in the words of the person, without a form. */
export function SimpleRequest({ draft, words, isCatalogOn, onServices }: Props) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const refresh = useRefreshRequests();
  const [asset, setAsset] = useState(draft.asset);
  const [place, setPlace] = useState(draft.place);
  const [category, setCategory] = useState<Entry | null>(null);
  const offered = useCategoriesWithoutService(isCatalogOn ? place?.facilityId ?? null : null);
  const creation = useCreationConditions(null);
  const { isAlreadySent, create } = useCreateOnce();
  const form = useForm({
    initial: { place: place?.id ?? '', categoryId: '', title: draft.title, description: draft.description },
    required: ['place', 'categoryId', 'title', 'description'],
    serverNames: { place: 'locationId' },
    submit: async (values) => {
      const recordingId = await words.keep(values.categoryId);
      const id = await create((headers) => words.send({
        ...whereOf(asset, place),
        categoryId: values.categoryId,
        title: values.title.trim(),
        description: values.description.trim(),
        ...creation.body,
      }, recordingId, headers));
      await refresh();
      if (id) {
        await navigate(requestAddress(id), { replace: true });
      }
    },
  });
  const chooseCategory = (next: Entry | null) => {
    setCategory(next);
    form.set('categoryId', next?.id ?? '');
  };
  const isCarried = !form.isPending && (draft.title !== '' || draft.description !== '');
  // The first service can be published while the form is open. Then the way to it is needed here too.
  const hasServices = isCatalogOn || (form.error instanceof ApiError && form.error.code === NEEDS_SERVICE);
  const isEmpty = isCatalogOn && offered.data?.length === 0;
  const isReady = !isCatalogOn || Boolean(offered.data?.length);
  if (isAlreadySent) {
    return <Banner role="status" status="success" container="card" title={t('requests.alreadySent')} />;
  }

  return (
    <>
      <UnsavedChanges isUnsaved={form.isUnsaved || isCarried || (words.sound !== null && !form.isPending)} subjects={SUBJECTS} />
      <ProblemBanner error={form.error} />
      <form {...form.formProps}>
        <VStack gap={6}>
          <RequestPlace
            asset={asset}
            onOtherPlace={() => setAsset(null)}
            place={place}
            onPlace={(next) => {
              // Another facility can have a service for this category.
              if (isCatalogOn && next?.facilityId !== place?.facilityId) {
                chooseCategory(null);
              }

              setPlace(next);
              form.set('place', next?.id ?? '');
            }}
            status={form.field('place').status}
          />
          <ProblemBanner error={offered.error} />
          {isCatalogOn && place && !offered.data && !offered.error && <Spinner label={t('common.loading')} />}
          {isEmpty && <Text role="status">{t('requests.onlyServices')}</Text>}
          {isReady && (
            <SettingsGroup title={t('requests.what')} help={t('requests.whatHelp')}>
              <RequestCategoryPicker
                value={category}
                onChange={chooseCategory}
                status={form.field('categoryId').status}
                isRequired
                {...(isCatalogOn && offered.data && { offered: offered.data })}
              />
              <TextInput {...form.field('title')} label={t('requests.subject')} />
              <RecordedWordsField
                words={words}
                categoryId={category?.id ?? null}
                needsCategory
                onWords={(text) => form.set('description', withWords(form.values.description, text))}
              />
              <TextArea {...form.field('description')} label={t('requests.description')} />
              <Text type="supporting" color="secondary">{t('requests.photosLater')}</Text>
            </SettingsGroup>
          )}
          {isReady && <CreationConditions creation={creation} error={form.error} />}
          <HStack gap={2} wrap="wrap">
            {!isEmpty && <Button type="submit" variant="primary" label={t('requests.send')} isLoading={form.isPending} />}
            {hasServices && (
              <Button
                label={t('requests.toServices')} isDisabled={form.isPending}
                onClick={() => onServices({ asset, place, title: form.values.title, description: form.values.description })}
              />
            )}
          </HStack>
        </VStack>
      </form>
    </>
  );
}
