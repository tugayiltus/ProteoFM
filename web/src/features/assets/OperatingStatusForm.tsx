import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useDates } from '../../shell/useDates';
import { useForm } from '../../shell/useForm';
import { SiteTimeInput } from '../reliability/SiteTimeInput';
import { useSiteTimes } from '../reliability/siteTimes';
import { oneOf, STATUSES, useOrgId, useRefreshAssets, type AssetDetails } from './assets';

const SOURCES = ['Observed', 'Reported', 'Measured'] as const satisfies readonly components['schemas']['OperatingStatusSource'][];

/** Says what an asset does now. It records no downtime and changes no work. */
export function OperatingStatusForm({ asset }: { asset: AssetDetails }) {
  const { t } = useTranslation();
  const { timeZone } = useDates();
  const refresh = useRefreshAssets();
  const path = { orgId: useOrgId(), id: asset.id };
  const times = useSiteTimes<'since'>(timeZone);
  const form = useForm({
    // An empty status is the present one, also after somebody else changed it.
    initial: { status: '', since: '', source: '', reason: '' },
    submit: async (values) => {
      const { since } = times.read({ since: values.since });
      const source = oneOf(SOURCES, values.source);
      const reason = values.reason.trim();
      const status = oneOf(STATUSES, values.status) ?? asset.operatingStatus;
      // What is not said stays away, so the server knows the difference to an answer.
      const body = { version: asset.version, status, ...(since && { since }), ...(source && { source }), ...(reason && { reason }) };
      try {
        await unwrap(api.POST('/api/v1/orgs/{orgId}/assets/{id}/operating-status', { params: { path }, body }));
      } catch (error) {
        // What was written stays, and the next try carries the present version.
        void refresh();
        throw error;
      }

      await refresh();
      form.clear();
    },
  });
  const isDisabled = !asset.isActive;
  const { value: source, onChange: setSource, ...sourceInput } = form.field('source');
  return (
    <form {...form.formProps}>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <VStack gap={4}>
        <ProblemBanner error={form.error} />
        <Selector
          {...form.field('status')}
          value={form.values.status || asset.operatingStatus}
          label={t('assets.operatingStatus')}
          options={STATUSES.map((value) => ({ value, label: t(`assets.${value}`) }))}
          isDisabled={isDisabled}
        />
        {!isDisabled && (
          <>
            <SiteTimeInput
              label={t('assets.since')}
              description={t('assets.sinceHelp', { zone: timeZone })}
              input={form.field('since')}
              onEntry={(isWrong) => times.onEntry('since', isWrong)}
            />
            <Selector
              {...sourceInput}
              label={t('assets.source')}
              placeholder={t('assets.sourceUnknown')}
              value={source || null}
              options={SOURCES.map((value) => ({ value, label: t(`assets.${value}`) }))}
              onChange={(next) => setSource(next ?? '')}
              hasClear
            />
            <TextArea {...form.field('reason')} label={t('assets.statusReason')} />
          </>
        )}
        <HStack>
          <Button label={t('assets.saveStatus')} type="submit" isDisabled={isDisabled} isLoading={form.isPending} />
        </HStack>
      </VStack>
    </form>
  );
}
