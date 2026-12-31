import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isConflict } from '../../api/queries';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useForm } from '../../shell/useForm';
import { oneOf, useOrgId } from '../assets/assets';
import { refuseWrong } from '../environment/environment';
import { numberInput, useWrongEntries } from '../maintenance/schedule';
import { AUDIENCES, sharingPolicyKey, type SharingPolicy } from './sharing';

type Decision = 'published' | 'withdrawn';

function PolicyForm({ policy, onPublished, onReload }: { policy: SharingPolicy; onPublished: () => Promise<unknown>; onReload: () => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const wrong = useWrongEntries();
  const { terms } = policy;
  const form = useForm({
    // Without an earlier decision nothing is suggested: how much is collected is the decision of the organization.
    initial: {
      purpose: terms?.purpose ?? '', audience: terms?.audience ?? '',
      samplingSeconds: terms?.samplingSeconds.toString() ?? '', retentionHours: terms?.retentionHours.toString() ?? '',
    },
    required: ['purpose', 'audience', 'samplingSeconds', 'retentionHours'],
    submit: async (values) => {
      refuseWrong(wrong);
      const body = {
        number: policy.number,
        purpose: values.purpose.trim(),
        // The form does not send without a choice, and the narrower audience stands for an unknown one.
        audience: oneOf(AUDIENCES, values.audience) ?? 'Organization',
        samplingSeconds: Number(values.samplingSeconds),
        retentionHours: Number(values.retentionHours),
      };
      await unwrap(api.PUT('/api/v1/orgs/{orgId}/location-sharing-policy', { params: { path: { orgId } }, body }));
      await onPublished();
    },
  });
  const { field, set } = form;
  const audience = field('audience');
  return (
    <form {...form.formProps}>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <VStack gap={6}>
        <ProblemBanner
          error={form.error}
          endContent={isConflict(form.error) ? <Button label={t('common.reload')} onClick={onReload} /> : undefined}
        />
        <SettingsGroup title={t('sharing.purpose')} help={t('sharing.purposeHelp')}>
          <TextArea {...field('purpose')} label={t('sharing.purpose')} />
        </SettingsGroup>
        <SettingsGroup title={t('sharing.audience')} help={t('sharing.audienceHelp', { right: t('workflows.roles.permission.ViewLiveLocations') })}>
          <RadioList
            label={t('sharing.audience')}
            value={audience.value}
            onChange={audience.onChange}
            isRequired
            {...(audience.status && { status: audience.status })}
          >
            {AUDIENCES.map((value) => <RadioListItem key={value} value={value} label={t(`sharing.audienceOf.${value}`)} />)}
          </RadioList>
        </SettingsGroup>
        <SettingsGroup title={t('sharing.amount')} help={t('sharing.amountHelp')}>
          <NumberInput
            {...numberInput({ field, set, watch: wrong.watch, name: 'samplingSeconds' })}
            label={t('sharing.samplingSeconds')}
            description={t('sharing.samplingRange')}
          />
          <NumberInput
            {...numberInput({ field, set, watch: wrong.watch, name: 'retentionHours' })}
            label={t('sharing.retentionHours')}
            description={t('sharing.retentionRange')}
          />
        </SettingsGroup>
        <Text color="secondary">{t('sharing.publishHelp')}</Text>
        <HStack><Button label={t('sharing.publish')} type="submit" variant="primary" isLoading={form.isPending} /></HStack>
      </VStack>
    </form>
  );
}

/** The decision of the organization about live positions. Without one nothing is collected. */
export default function SharingPolicyPage() {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const client = useQueryClient();
  const dates = useDates();
  const [last, setLast] = useState<Decision | null>(null);
  const { data, error } = useQuery({
    queryKey: sharingPolicyKey(orgId),
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/location-sharing-policy', { params: { path: { orgId } } })),
  });
  const isOn = Boolean(data?.terms);
  // The button that withdrew the decision is gone with it.
  useFocusAfter(isOn);
  const refresh = () => client.invalidateQueries({ queryKey: sharingPolicyKey(orgId) });
  const published = async () => {
    setLast('published');
    await refresh();
  };
  const withdraw = async () => {
    await unwrap(api.DELETE('/api/v1/orgs/{orgId}/location-sharing-policy', {
      params: { path: { orgId }, query: { number: data?.number ?? 0 } },
    }));
    setLast('withdrawn');
    // Not awaited: the question closes first and gives the focus back to its button. If both went at once, the focus
    // would fall to the start of the page instead of the title.
    void refresh();
  };
  return (
    <Page title={t('nav.sharingPolicy')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {last && <Done text={t(`sharing.${last}`)} />}
      {data && (
        <Banner
          role="status"
          status="info"
          container="card"
          title={t(isOn ? 'sharing.on' : 'sharing.off')}
          description={isOn && data.decidedAt ? t('sharing.decidedAt', { time: dates.dateTime(data.decidedAt) }) : t('sharing.offHelp')}
        />
      )}
      <Text>{t('sharing.policyHelp')}</Text>
      {/* The form starts again with the decision that counts, also after somebody else has made a new one. */}
      {data && <PolicyForm key={data.number} policy={data} onPublished={published} onReload={() => void refresh()} />}
      {isOn && (
        <SettingsGroup title={t('sharing.withdraw')} help={t('sharing.withdrawHelp')}>
          <HStack>
            <ConfirmButton label={t('sharing.withdraw')} question={t('sharing.withdrawQuestion')} onConfirm={withdraw} beforeOpen={refresh} />
          </HStack>
        </SettingsGroup>
      )}
    </Page>
  );
}
