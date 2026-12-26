import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { api, unwrap } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useForm } from '../../shell/useForm';
import { useOrgId, type Entry } from '../assets/assets';
import { RequestCategoryPicker } from '../workCatalog/CatalogPickers';
import { RequestPlace } from './RequestPlace';
import { placeOf, whereOf, type Place } from './place';
import { requestAddress, useRefreshRequests, type RequestAsset } from './requests';

interface Props {
  scanned: RequestAsset | null;
  /** The place that was already chosen in the catalog. */
  chosen?: Place | null;
}

/** A request in the words of the person, without a form. */
export function SimpleRequest({ scanned, chosen = null }: Props) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const orgId = useOrgId();
  const refresh = useRefreshRequests();
  const [asset, setAsset] = useState(scanned);
  const [place, setPlace] = useState(scanned ? placeOf(scanned) : chosen);
  const [category, setCategory] = useState<Entry | null>(null);
  const form = useForm({
    initial: { place: place?.id ?? '', categoryId: '', title: '', description: '' },
    required: ['place', 'categoryId', 'title', 'description'],
    serverNames: { place: 'locationId' },
    submit: async (values) => {
      const { id } = await unwrap(api.POST('/api/v1/orgs/{orgId}/requests', {
        params: { path: { orgId } },
        body: {
          ...whereOf(asset, place),
          categoryId: values.categoryId,
          title: values.title.trim(),
          description: values.description.trim(),
        },
      }));
      await refresh();
      await navigate(requestAddress(id), { replace: true });
    },
  });
  return (
    <>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <ProblemBanner error={form.error} />
      <form {...form.formProps}>
        <VStack gap={6}>
          <RequestPlace
            asset={asset}
            onOtherPlace={() => setAsset(null)}
            place={place}
            onPlace={(next) => {
              setPlace(next);
              form.set('place', next?.id ?? '');
            }}
            status={form.field('place').status}
          />
          <SettingsGroup title={t('requests.what')} help={t('requests.whatHelp')}>
            <RequestCategoryPicker
              value={category}
              onChange={(next) => {
                setCategory(next);
                form.set('categoryId', next?.id ?? '');
              }}
              status={form.field('categoryId').status}
              isRequired
            />
            <TextInput {...form.field('title')} label={t('requests.subject')} />
            <TextArea {...form.field('description')} label={t('requests.description')} />
            <Text type="supporting" color="secondary">{t('requests.photosLater')}</Text>
          </SettingsGroup>
          <HStack><Button type="submit" variant="primary" label={t('requests.send')} isLoading={form.isPending} /></HStack>
        </VStack>
      </form>
    </>
  );
}
