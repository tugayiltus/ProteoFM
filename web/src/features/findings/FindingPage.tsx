import { Badge } from '@astryxdesign/core/Badge';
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
import { useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import { DetailColumns } from '../../shell/DetailColumns';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { StackedGroups } from '../../shell/groupForm';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetAddress, assetEntry, placeName, useOrgId } from '../assets/assets';
import { useSuggestFrom } from '../assistance/suggestions';
import { ComplianceDocuments } from '../compliance/ComplianceDocuments';
import { detailOf, measuredValue, type MeasuredUnit } from '../fieldRules/fieldRules';
import { inspectionAddress } from '../inspections/inspections';
import { AssignFindingDialog } from './AssignFindingDialog';
import { CorrectDialog } from './CorrectDialog';
import { FindingHistory } from './FindingHistory';
import { RelatedWork } from './RelatedWork';
import { VerdictDialog } from './VerdictDialog';
import { FINDINGS_ADDRESS, SEVERITY_COLORS, STATE_COLORS, useFinding, useSendFinding, type FindingDetails } from './findings';

const WRITTEN = { whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' } as const;

const OUTCOME_COLORS = { Passed: 'success', Failed: 'error', Reopened: 'warning' } as const;

/** Every correction with the decisions about it. An earlier one stays when a later one follows. */
function Corrections({ finding: { corrections, verifications } }: { finding: FindingDetails }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const signed = (name: string | null, at: string) => `${name ?? t('workPage.formerMember')}, ${dateTime(at)}`;
  return (
    <SettingsGroup title={t('findings.corrections')}>
      {corrections.length === 0 && <Text color="secondary">{t('findings.noCorrections')}</Text>}
      {corrections.length > 0 && (
        <List hasDividers aria-label={t('findings.corrections')}>
          {corrections.map(({ id, rootCause, correction, prevention, correctedByName, correctedAt }) => (
            <ListItem
              key={id}
              label={signed(correctedByName, correctedAt)}
              description={(
                <VStack gap={2}>
                  <Text style={WRITTEN}>{`${t('findings.rootCause')}: ${rootCause}`}</Text>
                  <Text style={WRITTEN}>{`${t('findings.correction')}: ${correction}`}</Text>
                  {prevention && <Text style={WRITTEN}>{`${t('findings.prevention')}: ${prevention}`}</Text>}
                  {verifications.filter(({ correctionId }) => correctionId === id).map((one) => (
                    <VStack key={one.id} gap={1}>
                      <HStack><Badge variant={OUTCOME_COLORS[one.outcome]} label={t(`findings.outcome.${one.outcome}`)} /></HStack>
                      <Text style={WRITTEN}>{one.reason}</Text>
                      <Text color="secondary">{signed(one.decidedByName, one.decidedAt)}</Text>
                    </VStack>
                  ))}
                </VStack>
              )}
            />
          ))}
        </List>
      )}
    </SettingsGroup>
  );
}

/** The value that opened the finding and the last one after it. A value within the limits closes nothing. */
function Measurement({ measurement, unit, timeZone }: {
  measurement: NonNullable<FindingDetails['measurement']>;
  unit: MeasuredUnit;
  timeZone: string;
}) {
  const { t, i18n } = useTranslation();
  const { dateTimeIn } = useDates();
  const { quantity, least, most, value, measuredAt, latest } = measurement;
  const write = (one: number, at: string) => `${measuredValue(t, i18n.language, one, unit)}, ${dateTimeIn(timeZone, at)}`;
  return (
    <VStack gap={1}>
      <Text>{write(value, measuredAt)}</Text>
      <Text color="secondary">{detailOf(t, i18n.language, { kind: 'FinalMeasurement', quantity, unit, least, most })}</Text>
      {latest && (
        <>
          <Text>{`${t('findings.measuredAgain')}: ${write(latest.value, latest.measuredAt)}`}</Text>
          <HStack>
            <Badge variant={latest.isOutside ? 'error' : 'neutral'} label={t(latest.isOutside ? 'findings.stillOutside' : 'findings.nowInside')} />
          </HStack>
        </>
      )}
    </VStack>
  );
}

function Details({ finding: { item, description, createdByName, canSeeInspection, measurement, serialNumber, needsService } }: { finding: FindingDetails }) {
  const { t } = useTranslation();
  const { dateTime, dateTimeIn } = useDates();
  const account = useSignedIn();
  const { state, severity, isOverdue, asset, work, correctiveWork, dueAt, timeZone } = item;
  return (
    <SettingsGroup title={t('requests.status')}>
      <HStack gap={2} wrap="wrap">
        <Badge variant={STATE_COLORS[state]} label={t(`findings.state.${state}`)} />
        {isOverdue && <Badge variant="error" label={t('findings.overdue')} />}
      </HStack>
      {description && <Text style={WRITTEN}>{description}</Text>}
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('findings.severity')}>
          <Badge variant={SEVERITY_COLORS[severity]} label={t(`assets.${severity}`)} />
        </MetadataListItem>
        <MetadataListItem label={t('workOrders.responsible')}>{item.responsibleName ?? t('people.nobody')}</MetadataListItem>
        <MetadataListItem label={t('workOrders.due')}>{dueAt ? `${dateTimeIn(timeZone, dueAt)} (${timeZone})` : '–'}</MetadataListItem>
        <MetadataListItem label={t('requests.place')}>{placeName(item.path)}</MetadataListItem>
        {asset && (
          <MetadataListItem label={t('requests.asset')}>
            {isAllowedIn(account, 'ViewAssets', item.facilityId)
              ? <Link href={assetAddress(asset.id)}>{assetEntry(t, asset).label}</Link>
              : assetEntry(t, asset).label}
          </MetadataListItem>
        )}
        {measurement?.unit && (
          <MetadataListItem label={t('findings.outsideLimit')}>
            <Measurement measurement={measurement} unit={measurement.unit} timeZone={timeZone} />
          </MetadataListItem>
        )}
        {serialNumber && <MetadataListItem label={t('assets.serialNumber')}>{serialNumber}</MetadataListItem>}
        {needsService && <MetadataListItem label={t('findings.service')}>{t('workMaterials.service')}</MetadataListItem>}
        {work && (
          <MetadataListItem label={t('findings.foundDuring')}>
            <RelatedWork work={work} />
          </MetadataListItem>
        )}
        {canSeeInspection && item.inspectionId && (
          <MetadataListItem label={t('findings.form')}>
            <Link href={inspectionAddress(item.inspectionId)}>{t('inspections.one')}</Link>
          </MetadataListItem>
        )}
        {correctiveWork && (
          <MetadataListItem label={t('findings.correctiveWork')}>
            <RelatedWork work={correctiveWork} />
          </MetadataListItem>
        )}
        <MetadataListItem label={t('workOrders.enteredBy')}>{createdByName ?? '–'}</MetadataListItem>
        <MetadataListItem label={t('workOrders.enteredAt')}>{dateTime(item.createdAt)}</MetadataListItem>
        {item.closedAt && <MetadataListItem label={t('findings.closedAt')}>{dateTime(item.closedAt)}</MetadataListItem>}
      </MetadataList>
    </SettingsGroup>
  );
}

type OpenDialog = 'assign' | 'correct' | 'verify' | 'reopen';

/** One finding: who corrects it, what was done and who confirmed it. */
export default function FindingPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const orgId = useOrgId();
  const send = useSendFinding();
  const { data, error } = useFinding(id);
  const [open, setOpen] = useState<OpenDialog | null>(null);
  const close = () => setOpen(null);
  const order = useMutation({
    // The finding has one corrective work at most, whoever asks and however often.
    mutationFn: () => send([orgId, id, 'create-order'], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/findings/{id}/create-order', { params: { path: { orgId, id } }, headers }))
    )),
  });
  const suggestion = useSuggestFrom('Finding');
  useFocusAfter(open !== null || order.isPending || suggestion.isPending);
  const hasStep = data && (data.canVerify || data.canCorrect || data.canAssign || data.canCreateOrder || data.canReopen);
  const waits = data?.item.state === 'AwaitingVerification' && !data.canVerify;
  // Without a correction to write, the first thing that is missing is the person who writes it.
  const needsPerson = data && !data.canCorrect && !data.canVerify && !data.item.responsibleName;
  return (
    <Page
      title={data?.item.title ?? t('findings.finding')}
      actions={<Link href={FINDINGS_ADDRESS}>{t('findings.all')}</Link>}
    >
      <ProblemBanner error={error ?? order.error ?? suggestion.error} />
      <Unconfirmed error={order.error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <>
          {(hasStep || waits || data.isFollowedElsewhere) && (
            <StackedGroups value>
              <SettingsGroup title={t('permits.next')}>
                {waits && <Text color="secondary">{t('findings.waitsForSecond')}</Text>}
                {data.isFollowedElsewhere && <Text color="secondary">{t('findings.followedElsewhere')}</Text>}
                {hasStep && (
                  <HStack gap={2} wrap="wrap">
                    {data.canVerify && <Button label={t('findings.verify')} variant="primary" onClick={() => setOpen('verify')} />}
                    {data.canCorrect && <Button label={t('findings.correct')} variant="primary" onClick={() => setOpen('correct')} />}
                    {data.canAssign && (
                      <Button label={t('findings.assign')} {...(needsPerson && { variant: 'primary' })} onClick={() => setOpen('assign')} />
                    )}
                    {data.canCreateOrder && <Button label={t('findings.createOrder')} isLoading={order.isPending} onClick={() => order.mutate()} />}
                    {data.canCreateOrder && <Button label={t('suggestions.start')} isLoading={suggestion.isPending} onClick={() => suggestion.mutate(id)} />}
                    {data.canReopen && <Button label={t('findings.reopen')} onClick={() => setOpen('reopen')} />}
                  </HStack>
                )}
              </SettingsGroup>
            </StackedGroups>
          )}
          <DetailColumns facts={<Details finding={data} />}>
            <Corrections finding={data} />
            {data.canSeeInspection && data.item.inspectionId && <ComplianceDocuments source={{ inspectionId: data.item.inspectionId }} />}
            <FindingHistory id={id} />
          </DetailColumns>
        </>
      )}
      {data && open === 'assign' && <AssignFindingDialog finding={data} onClose={close} />}
      {data && open === 'correct' && <CorrectDialog finding={data} onClose={close} />}
      {data && (open === 'verify' || open === 'reopen') && <VerdictDialog finding={data} kind={open} onClose={close} />}
    </Page>
  );
}
