import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { isAllowedIn } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetEntry, placeName } from '../assets/assets';
import { InstructionNotices } from '../translations/InstructionNotices';
import { useInstruction } from '../translations/useInstruction';
import { workOrderAddress } from '../workOrders/workOrders';
import { InspectionPrint } from './InspectionPrint';
import { InspectionReading } from './InspectionReading';
import { ResultFindings } from './ResultFindings';
import { ResultLinks } from './ResultLinks';
import { ResultGaps, ResultValues } from './ResultValues';
import { SafetyNotice } from './SafetyNotice';
import { inspectionAddress, STATUS_COLORS, useInspectionForm } from './inspections';
import { useInspectionResult, type InspectionResultPage as ResultPage } from './results';

/** Who is responsible, where and when it was done, and what was done in the work. */
function Circumstances({ result: { inspection: { item, handedInByName }, solution, durationMinutes } }: { result: ResultPage }) {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const { status, work, path, asset, assigneeName, startedAt, handedInAt, timeZone } = item;
  const time = (instant: string | null) => (instant ? `${dateTimeIn(timeZone, instant)} (${timeZone})` : '–');
  return (
    <SettingsGroup title={t('inspectionResult.circumstances')}>
      <HStack><Badge variant={STATUS_COLORS[status]} label={t(`inspections.states.${status}`)} /></HStack>
      <MetadataList label={HALF_FOR_LABELS}>
        {work && (
          <MetadataListItem label={t('inspections.work')}>
            <Link href={workOrderAddress(work.id)}>{`${work.number} ${work.title}`}</Link>
          </MetadataListItem>
        )}
        <MetadataListItem label={t('requests.place')}>{placeName(path)}</MetadataListItem>
        {asset && <MetadataListItem label={t('requests.asset')}>{assetEntry(t, asset).label}</MetadataListItem>}
        <MetadataListItem label={t('workOrders.responsible')}>{assigneeName ?? '–'}</MetadataListItem>
        <MetadataListItem label={t('inspections.handedInBy')}>{handedInByName ?? '–'}</MetadataListItem>
        <MetadataListItem label={t('inspections.timeIn')}>{time(startedAt)}</MetadataListItem>
        <MetadataListItem label={t('inspections.timeOut')}>{time(handedInAt)}</MetadataListItem>
        <MetadataListItem label={t('fieldWork.duration')}>
          {durationMinutes === null ? '–' : t('maintenance.duration', { count: durationMinutes })}
        </MetadataListItem>
      </MetadataList>
      <VStack gap={1}>
        <Text type="label">{t('inspectionResult.solution')}</Text>
        <Text color={solution ? 'primary' : 'secondary'} style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
          {solution ?? t('inspectionResult.noSolution')}
        </Text>
      </VStack>
    </SettingsGroup>
  );
}

function Result({ id }: { id: string }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { data, error } = useInspectionResult(id);
  const form = useInspectionForm(id);
  const instruction = useInstruction(form.data);
  const { read } = instruction;
  const problem = error ?? form.error;
  const item = data?.inspection.item;
  return (
    <Page
      title={item ? t('inspectionResult.of', { title: item.procedure.title }) : t('inspectionResult.title')}
      actions={<Link href={inspectionAddress(id)}>{t('inspectionResult.toInspection')}</Link>}
    >
      <ProblemBanner error={problem} />
      {!(data && form.data) && !problem && <Spinner label={t('common.loading')} />}
      {data && (
        <VStack gap={6}>
          <SafetyNotice />
          <InstructionNotices instruction={instruction} />
          <ResultValues summary={data.summary} conformityScore={data.conformityScore} hasCriticalFailure={data.hasCriticalFailure} />
          <ResultGaps summary={data.summary} read={read} />
          <Circumstances result={data} />
          <ResultFindings findings={data.findings} />
          {form.data && <InspectionReading inspection={data.inspection} form={form.data} read={read} />}
          <InspectionPrint id={id} />
          {item?.status === 'HandedIn' && isAllowedIn(account, 'ManageWorkOrders', item.facilityId) && <ResultLinks inspectionId={id} />}
        </VStack>
      )}
    </Page>
  );
}

/** Everything about one inspection on one page. */
export default function InspectionResultPage() {
  const { id = '' } = useParams();
  return <Result key={id} id={id} />;
}
