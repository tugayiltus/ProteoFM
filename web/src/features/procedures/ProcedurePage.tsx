import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { Done } from '../../shell/Done';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { holdRuleAddress } from '../quality/holds';
import { typeName } from '../workCatalog/workCatalog';
import { ProcedureAction, type Choice } from './ProcedureAction';
import { readyFormAddress } from './gallery';
import { ProcedureBadge, Sector } from './labels';
import {
  canWriteProcedures, editProcedureAddress, previewAddress, PROCEDURES_ADDRESS, useDraft, useProcedure, useVersions, type ProcedureItem,
  type PublishedProcedureItem,
} from './procedures';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 220;
const CELL_WIDTH = 140;

/** Every version that was published. None of them changes any more, and each one can be looked at and copied. */
function Versions({ procedure, onCopy }: { procedure: ProcedureItem; onCopy: ((number: number) => void) | null }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const address = useAddressFilter();
  const { data, error } = useVersions(procedure.id, address.page);
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('procedures.versions')}</Heading>
      <Text type="supporting" color="secondary">{t('procedures.versionsHelp')}</Text>
      <ListFrame address={address} none={t('procedures.noVersions')} error={error} data={data}>
        <RecordTable<PublishedProcedureItem & Record<string, unknown>>
          aria-label={t('procedures.versions')}
          idKey="number"
          data={data?.items ?? []}
          columns={[
            {
              key: 'number', header: t('procedures.version'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ number }) => <Link href={previewAddress(procedure.id, number)}>{t('procedures.versionNumber', { number })}</Link>,
            },
            { key: 'title', header: t('procedures.name'), width: proportional(2, { minWidth: TITLE_WIDTH }) },
            {
              key: 'publishedAt', header: t('procedures.publishedAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ publishedAt }) => dateTime(publishedAt),
            },
            ...(onCopy ? [{
              key: 'copy', header: t('members.actions'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ number }: PublishedProcedureItem) => (
                <Button label={t('procedures.copyVersion', { number })} variant="ghost" onClick={() => onCopy(number)}>{t('procedures.copy')}</Button>
              ),
            }] : []),
          ]}
        />
      </ListFrame>
    </VStack>
  );
}

function Details({ procedure }: { procedure: ProcedureItem }) {
  const { t, i18n } = useTranslation();
  const { origin } = procedure;
  return (
    <VStack gap={3}>
      <HStack gap={2}><ProcedureBadge procedure={procedure} /></HStack>
      {procedure.description && <Text>{procedure.description}</Text>}
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('locations.code')}>{procedure.code}</MetadataListItem>
        <MetadataListItem label={t('procedures.version')}>{procedure.publishedNumber ?? '–'}</MetadataListItem>
        <MetadataListItem label={t('procedures.sector')}><Sector procedure={procedure} /></MetadataListItem>
        <MetadataListItem label={t('categories.category')}>{procedure.assetCategory?.name ?? '–'}</MetadataListItem>
        <MetadataListItem label={t('approvals.workType')}>{procedure.workType ? typeName(t, procedure.workType) : '–'}</MetadataListItem>
        {origin && (
          <MetadataListItem label={t('procedures.origin')}>
            <Link href={readyFormAddress(origin.code, i18n.language)}>{t('procedures.readyVersion', { code: origin.code, number: origin.version })}</Link>
          </MetadataListItem>
        )}
      </MetadataList>
    </VStack>
  );
}

function LoadedProcedure({ procedure }: { procedure: ProcedureItem }) {
  const { t } = useTranslation();
  const { id, title, isActive, publishedNumber } = procedure;
  const canWrite = canWriteProcedures(useSignedIn());
  const draft = useDraft(id, canWrite && isActive);
  const [choice, setChoice] = useState<Choice | null>(null);
  const [done, setDone] = useState<Choice['what'] | null>(null);
  const choose = (what: Choice['what'], number?: number) => {
    setDone(null);
    setChoice((last) => ({ what, procedure, visit: (last?.visit ?? 0) + 1, ...(number !== undefined && { number }) }));
  };
  const faults = draft.data?.faults.length ?? 0;
  return (
    <Page
      title={title}
      actions={(
        <>
          {canWrite && isActive && (
            <>
              <Button label={t('procedures.editDraft')} variant="primary" href={editProcedureAddress(id)} />
              <Button label={t('procedures.step.publish.action')} isDisabled={draft.data === undefined || faults > 0} onClick={() => choose('publish')} />
            </>
          )}
          {canWrite && (
            <MoreMenu
              label={t('people.actionsFor', { name: title })}
              items={isActive
                ? [
                  { label: t('procedures.details'), onClick: () => choose('details') },
                  { label: t('procedures.copy'), onClick: () => choose('copy') },
                  { label: t('procedures.step.archive.action'), onClick: () => choose('archive') },
                ]
                : [
                  { label: t('procedures.copy'), onClick: () => choose('copy') },
                  { label: t('procedures.step.activate.action'), onClick: () => choose('activate') },
                ]}
            />
          )}
          <Link href={PROCEDURES_ADDRESS}>{t('procedures.title')}</Link>
        </>
      )}
    >
      {done !== null && done !== 'copy' && done !== 'details' && <Done text={t(`procedures.step.${done}.done`)} />}
      {choice && (
        <ProcedureAction key={choice.visit} choice={choice} onDone={setDone} onClose={() => setChoice(null)} />
      )}
      <ProblemBanner error={draft.error} />
      {faults > 0 && (
        <Banner
          status="warning"
          container="card"
          title={t('procedures.hasFaults', { count: faults })}
          endContent={<Link href={editProcedureAddress(id)}>{t('procedures.toFaults')}</Link>}
        />
      )}
      <Details procedure={procedure} />
      <HStack gap={3} wrap="wrap">
        {canWrite && isActive && faults === 0 && <Link href={previewAddress(id)}>{t('procedures.previewDraft')}</Link>}
        {publishedNumber !== null && (
          <Link href={previewAddress(id, publishedNumber)}>{t('procedures.previewVersion', { number: publishedNumber })}</Link>
        )}
        {canWrite && publishedNumber !== null && <Link href={holdRuleAddress(id)}>{t('holdRule.title')}</Link>}
      </HStack>
      <Versions procedure={procedure} onCopy={canWrite ? (number) => choose('copy', number) : null} />
    </Page>
  );
}

/** One procedure: its details, its state and the history of its versions. */
export default function ProcedurePage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const { data, error } = useProcedure(id);
  return data
    ? <LoadedProcedure key={id} procedure={data} />
    : (
      <Page title={t('procedures.title')}>
        <ProblemBanner error={error} />
        {!error && <Spinner label={t('common.loading')} />}
      </Page>
    );
}
