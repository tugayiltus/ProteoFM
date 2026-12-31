import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useCallback, useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isAllowed } from '../../api/session';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { CategoryPicker } from '../assets/CategoryPicker';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { assetEntry, type Entry } from '../assets/assets';
import type { CategoryItem } from '../categories/categories';
import { FailureModeField } from './FailureModeField';
import type { Analysis } from './analyses';
import { useSendReliability } from './reliability';

const RATINGS = ['severity', 'occurrence', 'detection'] as const;
const LARGEST_RATING = 10;
const RATING_OPTIONS = Array.from({ length: LARGEST_RATING }, (_, index) => ({ value: String(index + 1), label: String(index + 1) }));
const SERVER_NAMES = {
  effect: 'rating.effect', cause: 'rating.cause', control: 'rating.control',
  severity: 'rating.severity', occurrence: 'rating.occurrence', detection: 'rating.detection',
};
const ALWAYS = ['effect', 'cause', ...RATINGS] as const;

/** A new analysis, or a change of one. What it is about stays: for something else there is another analysis. */
export function AnalysisDialog({ analysis, targetName, onClose }: { analysis: Analysis | null; targetName?: string; onClose: () => void }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const orgId = account.organization.id;
  const formId = useId();
  const { send, refresh } = useSendReliability();
  // What the person saw stays the base, also when the list behind it is read again.
  const [start] = useState(analysis);
  const [asset, setAsset] = useState<Entry | null>(null);
  const [category, setCategory] = useState<CategoryItem | null>(null);
  const [isForCategory, setIsForCategory] = useState(false);
  const rating = start?.rating;
  const form = useForm({
    initial: {
      assetId: '', categoryId: '', failureModeId: '', effect: rating?.effect ?? '', cause: rating?.cause ?? '', control: rating?.control ?? '',
      severity: rating ? String(rating.severity) : '', occurrence: rating ? String(rating.occurrence) : '', detection: rating ? String(rating.detection) : '',
      state: start?.isActive === false ? 'inactive' : 'active', reason: '',
    },
    required: start ? [...ALWAYS, 'reason'] : [isForCategory ? 'categoryId' : 'assetId', 'failureModeId', ...ALWAYS],
    serverNames: SERVER_NAMES,
    submit: async (values) => {
      const said = {
        effect: values.effect.trim(), cause: values.cause.trim(), control: values.control.trim() || null,
        severity: Number(values.severity), occurrence: Number(values.occurrence), detection: Number(values.detection),
      };
      if (start) {
        const body = { version: start.version, rating: said, isActive: values.state === 'active', reason: values.reason.trim() };
        await send([orgId, start.id, body], (headers) => unwrap(api.PUT('/api/v1/orgs/{orgId}/failure-analyses/{id}', {
          params: { path: { orgId, id: start.id } }, body, headers,
        })));
      } else {
        const body = {
          assetId: isForCategory ? null : values.assetId, categoryId: isForCategory ? values.categoryId : null,
          failureModeId: values.failureModeId, rating: said,
        };
        await send([orgId, 'analysis', body], (headers) => unwrap(api.POST('/api/v1/orgs/{orgId}/failure-analyses', {
          params: { path: { orgId } }, body, headers,
        })));
      }

      onClose();
    },
  });
  /** Only the assets that this person may rate. The list does not tell the site of an asset, so each allowed site is asked for its own. */
  const find = useCallback(async (search: string) => {
    const query = { ...(search.trim() && { search: search.trim() }), active: true, pageSize: LARGEST_ANSWER };
    const sites = isAllowed(account, 'ManageAssets')
      ? [{}]
      : account.permissions.filter(({ permission }) => permission === 'ManageAssets').flatMap(({ facilityIds }) => facilityIds ?? [])
        .map((facilityId) => ({ facilityId }));
    const answers = await Promise.all(sites.map((site) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/assets', { params: { path: { orgId }, query: { ...query, ...site } } }))
    )));
    return answers.flatMap(({ items }) => items).filter(({ isSample }) => !isSample).map((item) => assetEntry(t, item));
  }, [account, orgId, t]);
  return (
    <EditDialog
      title={start ? t('analyses.changeTitle', { name: start.failureMode }) : t('analyses.add')}
      {...(targetName && { subtitle: targetName })}
      error={form.error}
      isUnsaved={form.isUnsaved || asset !== null || category !== null}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {/* A category belongs to every site, so only a person for the whole organization may rate it. */}
          {!start && isAllowed(account, 'ManageAssets') && (
            <Selector
              label={t('analyses.target')}
              value={isForCategory ? 'category' : 'asset'}
              options={[{ value: 'asset', label: t('analyses.oneAsset') }, { value: 'category', label: t('analyses.oneCategory') }]}
              onChange={(target) => setIsForCategory(target === 'category')}
            />
          )}
          {!start && !isForCategory && (
            <RecordPicker
              label={t('assets.asset')}
              placeholder={t('common.choose')}
              none={t('assets.none')}
              find={find}
              value={asset}
              onChange={(entry) => {
                setAsset(entry);
                form.set('assetId', entry?.id ?? '');
              }}
              status={form.field('assetId').status}
              isRequired
            />
          )}
          {!start && isForCategory && (
            <CategoryPicker
              value={category}
              onChange={(entry) => {
                setCategory(entry);
                form.set('categoryId', entry?.id ?? '');
              }}
              status={form.field('categoryId').status}
            />
          )}
          {!start && <FailureModeField input={form.field('failureModeId')} present={null} isRequired />}
          <TextArea {...form.field('effect')} label={t('analyses.effect')} />
          <TextArea {...form.field('cause')} label={t('analyses.cause')} />
          <TextArea {...form.field('control')} label={t('analyses.control')} description={t('analyses.controlHelp')} />
          {RATINGS.map((name) => {
            const { value, onChange, ...input } = form.field(name);
            return (
              <Selector
                key={name}
                {...input}
                label={t(`analyses.${name}`)}
                description={t(`analyses.${name}Help`)}
                placeholder={t('common.choose')}
                value={value}
                options={RATING_OPTIONS}
                onChange={onChange}
              />
            );
          })}
          {start && (
            <Selector
              label={t('analyses.state')}
              value={form.values.state}
              options={[{ value: 'active', label: t('departments.active') }, { value: 'inactive', label: t('departments.inactive') }]}
              onChange={(next) => form.set('state', next)}
            />
          )}
          {start && <TextArea {...form.field('reason')} label={t('analyses.reason')} />}
        </VStack>
      </form>
    </EditDialog>
  );
}
