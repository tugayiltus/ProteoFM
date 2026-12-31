import { Banner } from '@astryxdesign/core/Banner';
import { CheckboxList, CheckboxListItem } from '@astryxdesign/core/CheckboxList';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { namedOption } from '../../shell/samples';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { ChoicesField } from '../vendors/LinkFields';
import { joined, listOf } from '../vendors/choices';
import { KEY_DAYS, SCOPES, USUAL_KEY_DAYS, useRefreshIntegrations, type IssuedKey } from './integrations';

/** Prices are part of the data sets, so nobody can read them alone. */
const withoutLoneCosts = (scopes: string[]) =>
  scopes.filter((scope) => scope !== 'ReadCosts' || scopes.includes('ReadDatasets'));

/** Connects an outside system. The answer holds its key, which the server never tells again. */
export function NewConnectionDialog({ onCreated, onClose }: { onCreated: (issued: IssuedKey) => void; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefreshIntegrations();
  const formId = useId();
  const { data: locations, error } = useLocationTree();
  const sites = (locations ?? [])
    .filter(({ kind, isActive }) => kind === 'Facility' && isActive)
    .map((site) => namedOption(t, site));
  const form = useForm({
    initial: { name: '', sourceSystem: '', scopes: '', facilityIds: '', validDays: USUAL_KEY_DAYS },
    required: ['name', 'sourceSystem', 'scopes', 'facilityIds', 'validDays'],
    // The key goes to the page only. What a form returns would stay in the cache of its requests.
    submit: async ({ name, sourceSystem, scopes, facilityIds, validDays }) => {
      const chosen = listOf(scopes);
      onCreated(await unwrap(api.POST('/api/v1/orgs/{orgId}/integrations/connectors', {
        params: { path: { orgId } },
        body: {
          name: name.trim(),
          sourceSystem: sourceSystem.trim(),
          scopes: SCOPES.filter((scope) => chosen.includes(scope)),
          facilityIds: listOf(facilityIds),
          validDays: Number(validDays),
        },
      })));
      await refresh();
    },
  });
  const scopes = form.field('scopes');
  const chosenScopes = listOf(scopes.value);
  return (
    <EditDialog
      title={t('integrations.create')}
      subtitle={t('integrations.createHelp')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('integrations.createSave')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <ProblemBanner error={error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TextInput {...form.field('name')} label={t('locations.name')} />
          <TextInput
            {...form.field('sourceSystem')}
            label={t('integrations.system')}
            description={t('integrations.systemHelp')}
            autoComplete="off"
            hasSpellCheck={false}
          />
          <CheckboxList
            label={t('integrations.scopes')}
            value={chosenScopes}
            onChange={(next) => scopes.onChange(joined(withoutLoneCosts(next)))}
            isRequired
            {...(scopes.status && { status: scopes.status })}
          >
            {SCOPES.map((scope) => (
              <CheckboxListItem
                key={scope}
                value={scope}
                label={t(`integrations.scope.${scope}`)}
                description={<Text type="supporting">{t(`integrations.scopeHelp.${scope}`)}</Text>}
                isDisabled={scope === 'ReadCosts' && !chosenScopes.includes('ReadDatasets')}
              />
            ))}
          </CheckboxList>
          <ChoicesField
            label={t('integrations.sites')}
            placeholder={t('integrations.chooseSites')}
            options={sites}
            field={form.field('facilityIds')}
          />
          <Selector
            {...form.field('validDays')}
            label={t('integrations.validity')}
            options={KEY_DAYS.map((count) => ({ value: String(count), label: t('guests.days', { count }) }))}
          />
          <Banner status="info" container="card" title={t('integrations.fixed')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
