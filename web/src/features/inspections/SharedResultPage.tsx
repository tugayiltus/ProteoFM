import { Badge } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router';
import { api, unwrap } from '../../api/client';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PublicPage } from '../../shell/PublicPage';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { fileNameOf } from '../../shell/fileName';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { placeName } from '../assets/assets';
import { SEVERITY_COLORS, STATE_COLORS } from '../findings/findings';
import { allFields, labelOf, type Field } from '../procedures/definition';
import { PdfDownload } from './PdfDownload';
import { ResultGaps, ResultValues } from './ResultValues';
import { SafetyNotice } from './SafetyNotice';
import { questionId } from './questionId';
import { readResultCode, useSharedResult, type SharedResult } from './results';
import { useAnswerText } from './useAnswerText';

/** The widest that the page gets, in pixels. */
const PAGE_WIDTH = 720;
const FALLBACK_NAME = 'inspection.pdf';

/** A recipient has no account, so times are those of the site. */
function useSiteTime(timeZone: string) {
  const { i18n } = useTranslation();
  const format = new Intl.DateTimeFormat(i18n.language, { dateStyle: 'medium', timeStyle: 'short', timeZone });
  return (instant: string) => `${format.format(new Date(instant))} (${timeZone})`;
}

/** One question with its answer. The pictures stand only in the PDF. */
function Reading({ field, result: { answers, evidence, heading } }: { field: Field; result: SharedResult }) {
  const { t } = useTranslation();
  const time = useSiteTime(heading.timeZone);
  const write = useAnswerText();
  const answer = answers.find(({ fieldId }) => fieldId === field.id);
  const pieces = evidence.filter(({ fieldId }) => fieldId === field.id);
  return (
    <VStack id={questionId(field.id)} tabIndex={-1} gap={1} role="group" aria-label={labelOf(field)}>
      <Text type="label">{labelOf(field)}</Text>
      {answer && <Text style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{write(field, answer)}</Text>}
      {!answer && pieces.length === 0 && <Text color="secondary">{t('inspections.noAnswer')}</Text>}
      {pieces.map(({ createdAt, note, signature }, index) => (
        // The server names no id here, and the list never changes while it is shown.
        <VStack key={`${index} ${createdAt}`} gap={0}>
          <Text>
            {signature
              ? t('inspectionResult.signedAs', { role: signature.role, time: time(signature.signedAt) })
              : t('inspectionResult.fileInPdf', { time: time(createdAt) })}
          </Text>
          {note && <Text color="secondary" style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{note}</Text>}
        </VStack>
      ))}
    </VStack>
  );
}

/** The questions that were visible. The others are neither answered nor named as a gap. */
function Answers({ result }: { result: SharedResult }) {
  const { t } = useTranslation();
  const { definition, answers, evidence, summary } = result;
  const shown = new Set([...answers, ...evidence, ...summary.unanswered, ...summary.notApplicable].map(({ fieldId }) => fieldId));
  const sections = definition.sections
    .map((section) => ({ section, fields: section.fields.filter(({ id }) => shown.has(id)) }))
    .filter(({ fields }) => fields.length > 0);
  return (
    <VStack gap={5}>
      <Heading level={2}>{t('inspectionResult.answers')}</Heading>
      {sections.map(({ section, fields }) => (
        <VStack key={section.id} gap={4}>
          <Heading level={3}>{[section.number, section.code, section.title].filter(Boolean).join(' ')}</Heading>
          {fields.map((field) => <Reading key={field.id} field={field} result={result} />)}
        </VStack>
      ))}
    </VStack>
  );
}

function Findings({ findings }: Pick<SharedResult, 'findings'>) {
  const { t } = useTranslation();
  return (
    <SettingsGroup title={t('findings.title')}>
      {findings.length === 0 && <Text color="secondary">{t('inspectionResult.noFindings')}</Text>}
      {findings.length > 0 && (
        <List hasDividers aria-label={t('findings.title')}>
          {findings.map(({ title, severity, state }, index) => (
            <ListItem
              // The server names no id here, and the list never changes while it is shown.
              key={`${index} ${title}`}
              label={title}
              description={(
                <HStack gap={1} wrap="wrap">
                  <Badge variant={STATE_COLORS[state]} label={t(`findings.state.${state}`)} />
                  <Badge variant={SEVERITY_COLORS[severity]} label={t(`assets.${severity}`)} />
                </HStack>
              )}
            />
          ))}
        </List>
      )}
    </SettingsGroup>
  );
}

function Shown({ result, code }: { result: SharedResult; code: string }) {
  const { t } = useTranslation();
  const time = useSiteTime(result.heading.timeZone);
  const { heading: { organization, place, asset, work }, handedInAt, handedInByName, expiresAt, definition } = result;
  return (
    <VStack gap={6}>
      <SafetyNotice />
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('inspectionResult.organization')}>{organization}</MetadataListItem>
        <MetadataListItem label={t('requests.place')}>{placeName(place)}</MetadataListItem>
        {asset && <MetadataListItem label={t('requests.asset')}>{asset}</MetadataListItem>}
        {work && <MetadataListItem label={t('inspections.work')}>{work}</MetadataListItem>}
        <MetadataListItem label={t('procedures.version')}>{result.procedureNumber}</MetadataListItem>
        <MetadataListItem label={t('inspections.handedInBy')}>{handedInByName ?? '–'}</MetadataListItem>
        <MetadataListItem label={t('inspections.timeOut')}>{handedInAt ? time(handedInAt) : '–'}</MetadataListItem>
        <MetadataListItem label={t('join.validUntil')}>{time(expiresAt)}</MetadataListItem>
      </MetadataList>
      <ResultValues summary={result.summary} conformityScore={result.conformityScore} hasCriticalFailure={result.hasCriticalFailure} />
      <ResultGaps summary={result.summary} />
      <Findings findings={result.findings} />
      {allFields(definition).length > 0 && <Answers result={result} />}
      <PdfDownload
        help={t('inspectionResult.sharedPrintHelp')}
        read={async (language) => {
          const call = api.POST('/api/v1/guest/results/print', { body: { code, language }, parseAs: 'blob' });
          return { content: await unwrap<Blob>(call), name: fileNameOf((await call).response, FALLBACK_NAME) };
        }}
      />
    </VStack>
  );
}

function Opened({ code }: { code: string }) {
  const { t } = useTranslation();
  const { data, error, refetch, isFetching } = useSharedResult(code);
  return (
    <PublicPage title={data ? t('inspectionResult.of', { title: data.procedureTitle }) : t('inspectionResult.title')} width={PAGE_WIDTH}>
      {error && (
        <ProblemBanner
          error={error}
          endContent={<Button label={t('common.retry')} isLoading={isFetching} onClick={() => void refetch()} />}
        />
      )}
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && <Shown result={data} code={code} />}
    </PublicPage>
  );
}

/** The result of an inspection for a recipient without an account. The code in the address is the only way to it. */
export default function SharedResultPage() {
  const { t } = useTranslation();
  const code = readResultCode(useLocation().hash);
  return code
    ? <Opened key={code} code={code} />
    : (
      <PublicPage title={t('inspectionResult.title')}>
        <Banner status="warning" container="card" title={t('guests.keyMissing')} />
      </PublicPage>
    );
}
