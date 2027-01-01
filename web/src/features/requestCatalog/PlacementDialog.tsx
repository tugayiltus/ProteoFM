import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Banner } from '@astryxdesign/core/Banner';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { MultiSelector } from '@astryxdesign/core/MultiSelector';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { useNumberEntries } from '../fieldRules/useNumberEntries';
import { useLocationTree } from '../locations/locations';
import { useAllTeams } from '../teams/teams';
import { useAllRequestCategories, useRefreshRequestCategories, type RequestCategoryItem } from '../workCatalog/workCatalog';
import { CategorySelector } from './CategorySelector';
import { LARGEST_POSITION } from './ServiceDialog';
import { usePlacement, type CategoryPlacement } from './catalog';
import { ICONS, type IconName } from './icons';
import { withBelow } from './tree';

const YES = 'yes';
const BETWEEN = ',';
const asList = (text: string) => text.split(BETWEEN).filter(Boolean);

interface Props { category: RequestCategoryItem; onClose: () => void }

/** Where a category stands in the catalog, and whether its requests are sensitive. */
export function PlacementDialog({ category, onClose }: Props) {
  const { t } = useTranslation();
  const { data, error } = usePlacement(category.id);
  return data ? <PlacementForm category={category} placement={data} onClose={onClose} /> : (
    <EditDialog
      title={t('requestCatalog.placementOf', { name: category.name })}
      error={error} isUnsaved={false} isSaving={false} onReload={onClose} onClose={onClose}
    >
      {!error && <Spinner label={t('common.loading')} />}
    </EditDialog>
  );
}

function PlacementForm({ category, placement, onClose }: Props & { placement: CategoryPlacement }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefreshRequestCategories();
  // What the person saw stays the base, also when it is read again.
  const [start] = useState(placement);
  const [isAsking, setIsAsking] = useState(false);
  const { data: categories } = useAllRequestCategories();
  const { data: tree, error: treeError } = useLocationTree();
  const { data: teams, error: teamsError } = useAllTeams(true);
  const { watch, requireReadable } = useNumberEntries();
  const form = useForm({
    initial: {
      parentId: start.parentId ?? '',
      position: String(start.position),
      description: start.description ?? '',
      icon: start.icon ?? '',
      isSensitive: start.isSensitive ? YES : '',
      teamIds: start.teamIds.join(BETWEEN),
    },
    required: ({ isSensitive }) => (isSensitive === YES ? ['teamIds'] : []),
    submit: async (values) => {
      requireReadable();
      const isSensitive = values.isSensitive === YES;
      await unwrap(api.PUT('/api/v1/orgs/{orgId}/request-categories/{id}/placement', {
        params: { path: { orgId, id: category.id } },
        body: {
          version: start.version,
          parentId: values.parentId || null,
          position: Number(values.position),
          description: values.description.trim() || null,
          icon: values.icon || null,
          isSensitive,
          teamIds: isSensitive ? asList(values.teamIds) : [],
        },
      }));
      await refresh();
      onClose();
    },
  });
  const isSensitive = form.values.isSensitive === YES;
  const chosen = asList(form.values.teamIds);
  const teamsOf = (facilityId: string) => (teams ?? []).filter((team) => team.facilityId === facilityId && (team.isActive || chosen.includes(team.id)));
  const facilities = (tree ?? []).filter(({ id, kind }) => kind === 'Facility' && teamsOf(id).length > 0);
  const save = () => {
    // Nobody can take this step back, so it is asked about once more.
    if (isSensitive && !start.isSensitive && chosen.length > 0) {
      setIsAsking(true);
      return;
    }

    void form.send();
  };
  return (
    <EditDialog
      title={t('requestCatalog.placementOf', { name: category.name })}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      onSave={save}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <VStack gap={4}>
        <ProblemBanner error={treeError ?? teamsError} />
        <CategorySelector
          label={t('requestCatalog.parent')}
          placeholder={t('requestCatalog.noParent')}
          value={form.values.parentId}
          onChange={(id) => form.set('parentId', id)}
          without={withBelow(categories ?? [], category.id)}
          status={form.field('parentId').status}
        />
        <NumberInput
          label={t('requestCatalog.position')}
          description={t('requestCatalog.positionHelp')}
          value={Number(form.values.position)}
          onChange={(value) => form.set('position', String(value))}
          onEntryErrorChange={watch('position')}
          min={0}
          max={LARGEST_POSITION}
          isIntegerOnly
        />
        <TextArea {...form.field('description')} label={t('requests.description')} />
        <Selector
          label={t('requestCatalog.icon')}
          placeholder={t('requestCatalog.noIcon')}
          value={form.values.icon || null}
          options={(Object.keys(ICONS) as IconName[]).map((value) => ({ value, label: t(`requestCatalog.icons.${value}`) }))}
          onChange={(value) => form.set('icon', value ?? '')}
          hasClear
        />
        <CheckboxInput
          label={t('requestCatalog.sensitive')}
          description={t(start.isSensitive ? 'requestCatalog.staysSensitive' : 'requestCatalog.sensitiveHelp')}
          value={isSensitive}
          isDisabled={start.isSensitive}
          onChange={(value) => form.set('isSensitive', value ? YES : '')}
        />
        {isSensitive && (
          <>
            <Banner status="warning" container="card" title={t('requestCatalog.sensitiveWarning')} description={t('requestCatalog.sensitiveWho')} />
            {facilities.length === 0 && !treeError && !teamsError && <Banner status="info" container="card" title={t('requestCatalog.noTeams')} />}
            {facilities.map(({ id, name }) => {
              const offered = teamsOf(id);
              const here = offered.map((team) => team.id);
              return (
                <MultiSelector
                  key={id}
                  label={t('requestCatalog.teamsIn', { name })}
                  placeholder={t('requestCatalog.noTeam')}
                  options={offered.map((team) => ({ value: team.id, label: team.name }))}
                  value={chosen.filter((team) => here.includes(team))}
                  onChange={(next) => form.set('teamIds', [...chosen.filter((team) => !here.includes(team)), ...next].join(BETWEEN))}
                  triggerDisplay="labels"
                  {...(form.field('teamIds').status && { status: { type: 'error' as const, message: t('requestCatalog.teamNeeded') } })}
                />
              );
            })}
          </>
        )}
      </VStack>
      <AlertDialog
        isOpen={isAsking}
        onOpenChange={setIsAsking}
        title={t('requestCatalog.sensitiveTitle', { name: category.name })}
        description={`${t('requestCatalog.sensitiveWarning')} ${t('requestCatalog.sensitiveWho')}`}
        actionLabel={t('requestCatalog.makeSensitive')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        onAction={() => {
          setIsAsking(false);
          void form.send();
        }}
      />
    </EditDialog>
  );
}
