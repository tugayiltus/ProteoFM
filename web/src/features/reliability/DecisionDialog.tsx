import { Banner } from '@astryxdesign/core/Banner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { PlanProblems } from '../maintenance/labels';
import { useRefreshMaintenance } from '../maintenance/maintenance';
import type { Proposal } from './proposals';
import { useSendReliability } from './reliability';
import { useIntervalText } from './useIntervalText';

export type Decision = 'accept' | 'reject';

/** What a person has to do next when the plan no longer takes this proposal. */
const NEXT_STEPS = {
  'maintenance.wrong_state': 'draftOpen',
  'version.conflict': 'planChanged',
  'validation.failed': 'planUnfit',
} as const;

const ADDRESSES = {
  accept: '/api/v1/orgs/{orgId}/interval-proposals/{id}/accept',
  reject: '/api/v1/orgs/{orgId}/interval-proposals/{id}/reject',
} as const;

const SHOWN = ['reason'];

function nextStepOf(decision: Decision, error: unknown) {
  if (decision !== 'accept' || !(error instanceof ApiError) || SHOWN.some((name) => name in error.fields)) {
    return null;
  }

  return Object.entries(NEXT_STEPS).find(([code]) => code === error.code)?.[1] ?? null;
}

interface Props {
  proposal: Proposal;
  assetName: string;
  decision: Decision;
  /** Sends the decision, and leads the focus to the title when the buttons of the page go with it. */
  thenTitle: (action: () => Promise<void>) => Promise<void>;
  onClose: () => void;
}

/** The decision about a proposal. Before it is sent the dialog says what changes in the plan, and that nothing has changed yet. */
export function DecisionDialog({ proposal, assetName, decision, thenTitle, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const formId = useId();
  const intervalText = useIntervalText();
  const { send, refresh } = useSendReliability();
  const refreshPlans = useRefreshMaintenance();
  // What the person saw stays the base, also when the page behind the dialog is read again.
  const [{ id, version, present, proposed }] = useState(proposal);
  const isAccepting = decision === 'accept';
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      const body = { version, reason: reason.trim() };
      try {
        await thenTitle(() => send([orgId, id, decision, body], (headers) => unwrap(api.POST(ADDRESSES[decision], {
          params: { path: { orgId, id } }, body, headers,
        }))));
      } finally {
        if (isAccepting) {
          void refreshPlans();
        }
      }

      onClose();
    },
  });
  const nextStep = nextStepOf(decision, form.error);
  return (
    <EditDialog
      title={t(`intervals.${decision}Title`)}
      subtitle={assetName}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t(`intervals.${decision}`)}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      {nextStep && <Banner status="info" container="card" title={t(`intervals.${nextStep}`)} />}
      {nextStep === 'planUnfit' && <PlanProblems error={form.error} shown={SHOWN} />}
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Text>
            {isAccepting ? t('intervals.acceptHelp', { present: intervalText(present), proposed: intervalText(proposed) }) : t('intervals.rejectHelp')}
          </Text>
          {isAccepting && <Text>{t('intervals.onlyThen')}</Text>}
          <TextArea {...form.field('reason')} label={t('intervals.reason')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
