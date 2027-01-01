import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Badge } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { isAllowedSomewhere } from '../../api/session';
import { DetailColumns } from '../../shell/DetailColumns';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { placeName } from '../assets/assets';
import { FileLink } from '../files/FileLink';
import { useWorkOrder, workOrderAddress } from '../workOrders/workOrders';
import { PermitDialog } from './PermitDialog';
import { PermitReasonDialog } from './PermitReasonDialog';
import { PermitSignDialog } from './PermitSignDialog';
import { PermitTermsView } from './PermitTermsView';
import { RenewPermitDialog } from './RenewPermitDialog';
import { StartPermitDialog } from './StartPermitDialog';
import {
  permitAddress, PERMITS_ADDRESS, permitTypeName, PERMIT_COLORS, useIsOnline, usePermit, usePermitSteps, type PermitAction, type PermitDetails,
} from './permits';

const WRITTEN = { whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' } as const;
/** The steps that ask for no entry. The other ones open a dialog. */
const PLAIN = { Submit: 'submit', Review: 'review', Withdraw: 'withdraw', Close: 'close' } as const satisfies Partial<Record<PermitAction, string>>;
type PlainStep = keyof typeof PLAIN;
type AskingStep = Exclude<PermitAction, PlainStep>;
const isPlain = (step: PermitAction): step is PlainStep => step in PLAIN;
/** The step that brings the permit forward stands out. */
const FORWARD: readonly PermitAction[] = ['Submit', 'Review', 'Approve', 'Start', 'HandBack', 'Close'];

/** What the person can do now. The server decides about permits, so without a connection no step is offered. */
function Steps({ permit, onAsk, onDone }: { permit: PermitDetails; onAsk: (step: AskingStep) => void; onDone: () => void }) {
  const { t } = useTranslation();
  const isOnline = useIsOnline();
  const steps = usePermitSteps(permit.item.id);
  const [isAsking, setIsAsking] = useState(false);
  const run = useMutation({
    mutationFn: (step: PlainStep) => steps[PLAIN[step]]({ version: permit.version }),
    onSuccess: onDone,
    onError: () => void steps.refresh(),
    onSettled: () => setIsAsking(false),
  });
  // A plain step takes its own button away.
  useFocusAfter(run.isPending);
  const take = (step: PermitAction) => {
    if (!isPlain(step)) {
      onAsk(step);
    } else if (step === 'Withdraw') {
      // Nobody can bring a withdrawn permit back, so this step asks first.
      setIsAsking(true);
    } else {
      run.mutate(step);
    }
  };
  const { state } = permit.item;
  const waitsForOthers = permit.isOwn && ['Submitted', 'Reviewed', 'HandedBack'].includes(state);
  if (permit.actions.length === 0 && !waitsForOthers && !run.error) {
    return null;
  }

  return (
    <SettingsGroup title={t('permits.next')} help={t(`permits.nextHelp.${state === 'Closed' || state === 'Refused' || state === 'Withdrawn' || state === 'Renewed' ? 'Over' : state}`)}>
      <ProblemBanner error={run.error} />
      <Unconfirmed error={run.error} />
      {!isOnline && <Banner status="warning" container="card" title={t('permits.offline')} />}
      {waitsForOthers && <Text>{t('permits.otherPerson')}</Text>}
      <HStack gap={2} wrap="wrap">
        {permit.actions.map((step) => (
          <Button
            key={step}
            label={t(`permits.actions.${step}`)}
            variant={FORWARD.includes(step) ? 'primary' : 'secondary'}
            isDisabled={!isOnline || (run.isPending && run.variables !== step)}
            isLoading={run.isPending && run.variables === step}
            onClick={() => take(step)}
          />
        ))}
      </HStack>
      <AlertDialog
        isOpen={isAsking}
        onOpenChange={setIsAsking}
        title={t('permits.actions.Withdraw')}
        description={t('permits.withdrawQuestion')}
        actionLabel={t('permits.actions.Withdraw')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        isActionLoading={run.isPending}
        onAction={() => run.mutate('Withdraw')}
      />
    </SettingsGroup>
  );
}

function Facts({ permit: { item, typeVersion, gap, stopReason, renewedFromId, crew, extraMeasures } }: { permit: PermitDetails }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const time = (instant: string) => `${dateTimeIn(item.timeZone, instant)} (${item.timeZone})`;
  return (
    <SettingsGroup title={t('permits.one')}>
      <HStack gap={2} wrap="wrap"><Badge variant={PERMIT_COLORS[item.state]} label={t(`permits.states.${item.state}`)} /></HStack>
      {gap && <Banner status="warning" container="card" title={t(`permits.gaps.${gap}`)} />}
      {stopReason && item.state === 'Suspended' && <Text>{t(`permits.stops.${stopReason}`)}</Text>}
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('permits.work')}>
          <Link href={workOrderAddress(item.workOrderId)}>{`${item.workOrderNumber} ${item.workOrderTitle}`}</Link>
        </MetadataListItem>
        <MetadataListItem label={t('requests.place')}>{placeName(item.place)}</MetadataListItem>
        <MetadataListItem label={t('permits.validFrom')}>{time(item.validFrom)}</MetadataListItem>
        <MetadataListItem label={t('permits.validUntil')}>{time(item.validUntil)}</MetadataListItem>
        <MetadataListItem label={t('permits.applicant')}>{item.applicantName ?? t('workPage.formerMember')}</MetadataListItem>
        <MetadataListItem label={t('permits.version')}>{typeVersion}</MetadataListItem>
        {renewedFromId && (
          <MetadataListItem label={t('permits.renewedFrom')}><Link href={permitAddress(renewedFromId)}>{t('permits.earlier')}</Link></MetadataListItem>
        )}
      </MetadataList>
      <List aria-label={t('permits.crew')} header={t('permits.crew')} hasDividers>
        {crew.map(({ id, name, isActive, isQualified }) => (
          <ListItem key={id} label={name} {...((!isActive || !isQualified) && { description: <Text type="supporting">{t('permits.unqualified')}</Text> })} />
        ))}
      </List>
      {extraMeasures && <Text style={WRITTEN}>{`${t('permits.extraMeasures')}: ${extraMeasures}`}</Text>}
    </SettingsGroup>
  );
}

/** What happened to the permit, with the signatures. They are files of the work, so who sees the work sees them. */
function Course({ permit: { item, steps, approvalFileId, handBackFileId } }: { permit: PermitDetails }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { data: work, error } = useWorkOrder(item.workOrderId);
  const signatureOf = (action: PermitAction) => {
    const id = action === 'Approve' ? approvalFileId : action === 'HandBack' ? handBackFileId : null;
    return id === null ? undefined : work?.files.find((file) => file.id === id);
  };
  return (
    <SettingsGroup title={t('assets.history')}>
      <ProblemBanner error={error} />
      {steps.length === 0 && <Text color="secondary">{t('permits.notSubmitted')}</Text>}
      {steps.length > 0 && (
        <List aria-label={t('assets.history')} hasDividers>
          {steps.map(({ action, actorName, at, note }) => {
            const file = signatureOf(action);
            return (
              <ListItem
                key={`${action} ${at}`}
                label={t(action === 'Suspend' && item.state === 'Expired' ? 'permits.states.Expired' : `permits.steps.${action}`)}
                description={(
                  <VStack gap={0}>
                    <Text type="supporting">{[actorName, dateTimeIn(item.timeZone, at)].filter(Boolean).join(', ')}</Text>
                    {note && <Text style={WRITTEN}>{note}</Text>}
                    {file && <HStack gap={1} wrap="wrap"><Text>{`${t('permits.signature')}:`}</Text><FileLink file={file} /></HStack>}
                  </VStack>
                )}
              />
            );
          })}
        </List>
      )}
    </SettingsGroup>
  );
}

function Permit({ id }: { id: string }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const canReadSkills = isAllowedSomewhere(useSignedIn(), 'ManageWorkOrders');
  const { data, error } = usePermit(id);
  const [step, setStep] = useState<AskingStep | null>(null);
  const [hasSaved, setHasSaved] = useState(false);
  const close = () => setStep(null);
  const saved = () => {
    setHasSaved(true);
    close();
  };
  useFocusAfter(step !== null);
  return (
    <Page
      title={data ? t('permits.titleOf', { type: permitTypeName(t, data.item.type), number: data.item.workOrderNumber }) : t('permits.one')}
      actions={<Link href={PERMITS_ADDRESS}>{t('permits.all')}</Link>}
    >
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <VStack gap={6}>
          {hasSaved && <Done text={t('common.saved')} />}
          <Steps
            permit={data}
            onAsk={(next) => {
              setHasSaved(false);
              setStep(next);
            }}
            onDone={() => setHasSaved(true)}
          />
          <DetailColumns facts={<Facts permit={data} />}>
            <SettingsGroup title={t('permits.terms')} help={t('permits.termsHelp')}>
              <PermitTermsView terms={data.terms} canReadSkills={canReadSkills} />
            </SettingsGroup>
            <Course permit={data} />
          </DetailColumns>
          {step === 'Edit' && (
            <PermitDialog
              work={{ id: data.item.workOrderId, title: data.item.workOrderTitle, timeZone: data.item.timeZone }}
              edited={data}
              onSaved={saved}
              onClose={close}
            />
          )}
          {(step === 'Approve' || step === 'HandBack') && <PermitSignDialog permit={data} step={step} onSaved={saved} onClose={close} />}
          {(step === 'Refuse' || step === 'Suspend') && <PermitReasonDialog permit={data} step={step} onSaved={saved} onClose={close} />}
          {step === 'Start' && <StartPermitDialog permit={data} onSaved={saved} onClose={close} />}
          {step === 'Renew' && (
            <RenewPermitDialog
              permit={data}
              onSaved={(next) => {
                saved();
                if (next) {
                  void navigate(permitAddress(next));
                }
              }}
              onClose={close}
            />
          )}
        </VStack>
      )}
    </Page>
  );
}

/** One permit: what it says, who may work under it, what happened, and what the person can do now. */
export default function PermitPage() {
  const { id = '' } = useParams();
  return <Permit key={id} id={id} />;
}
