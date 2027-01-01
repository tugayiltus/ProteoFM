import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { createPortal } from 'react-dom';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { isAllowedIn } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SampleMark } from '../../shell/SampleMark';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { useOrgId } from '../assets/assets';
import { useCreateLabel, useLabel, useLabelDrawing, writeLabelCode, type LabelledRecord } from './labels';

type LabelItem = components['schemas']['LabelItem'];

const PREVIEW_WIDTH = 240;

const TEXTS = {
  asset: { help: 'labels.help', none: 'labels.none', renewQuestion: 'labels.renewQuestion', back: 'assets.back' },
  location: { help: 'labels.locationHelp', none: 'labels.locationNone', renewQuestion: 'labels.locationRenewQuestion', back: 'labels.backToLocation' },
} as const;

interface Props {
  record: LabelledRecord;
  /** Reads what is shown about the record again after a change. */
  refresh: () => Promise<void>;
}

/** On paper there is only the label, 50 mm wide, on one page. */
const PRINT_STYLE = `
.printed-label { display: none; }
@media print {
  body > :not(.printed-label) { display: none !important; }
  .printed-label { display: block; width: 50mm; }
}`;

function PrintedLabel({ source }: { source: string }) {
  return createPortal(
    <>
      <style>{PRINT_STYLE}</style>
      <img className="printed-label" data-testid="printed-label" src={source} alt="" />
    </>,
    document.body,
  );
}

function CurrentLabel({ record, label, canManage, refresh }: Props & { label: LabelItem; canManage: boolean }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const orgId = useOrgId();
  const { data: source, error } = useLabelDrawing(record, label.id);
  const create = useCreateLabel(record);
  const revoke = () => unwrap(api.POST('/api/v1/orgs/{orgId}/labels/{id}/revoke', { params: { path: { orgId, id: label.id } } })).finally(refresh);
  return (
    <>
      <ProblemBanner error={error} />
      {!source && !error && <Spinner label={t('common.loading')} />}
      {source && <img src={source} alt={t('labels.title', { name: record.name })} width={PREVIEW_WIDTH} />}
      {source && <PrintedLabel source={source} />}
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('labels.code')}>{writeLabelCode(label.code)}</MetadataListItem>
        <MetadataListItem label={t('labels.createdAt')}>{dateTime(label.createdAt)}</MetadataListItem>
      </MetadataList>
      <HStack gap={2} wrap="wrap">
        <Button label={t('labels.print')} variant="primary" isDisabled={!source} onClick={() => window.print()} />
        {canManage && record.takesNewLabel && (
          <ConfirmButton label={t('labels.renew')} question={t(TEXTS[record.kind].renewQuestion)} onConfirm={() => create().finally(refresh)} />
        )}
        {canManage && <ConfirmButton label={t('labels.revoke')} question={t('labels.revokeQuestion')} onConfirm={revoke} />}
      </HStack>
    </>
  );
}

function FirstLabel({ record, canManage, refresh }: Props & { canManage: boolean }) {
  const { t } = useTranslation();
  const send = useCreateLabel(record);
  const create = useMutation({ mutationFn: () => send().finally(refresh) });
  return (
    <>
      <ProblemBanner error={create.error} />
      <EmptyState
        title={t(TEXTS[record.kind].none)}
        headingLevel={2}
        actions={canManage && record.takesNewLabel && <Button label={t('labels.create')} variant="primary" isLoading={create.isPending} onClick={() => create.mutate()} />}
      />
    </>
  );
}

/** The valid label of an asset or a location, to print, to replace and to revoke. */
export function OneLabel({ record, refresh }: Props) {
  const { t } = useTranslation();
  const canManage = isAllowedIn(useSignedIn(), 'ManageLabels', record.facilityId);
  const { data: label, error } = useLabel(record);
  const texts = TEXTS[record.kind];
  return (
    <Page title={t('labels.title', { name: record.name })} actions={<Link href={record.address}>{t(texts.back)}</Link>}>
      {record.isSample && <HStack><SampleMark /></HStack>}
      <Text type="body">{t(texts.help)}</Text>
      {!record.takesNewLabel && <Banner status="warning" container="card" title={t('labels.locationClosed')} />}
      <ProblemBanner error={error} />
      {label === undefined && !error && <Spinner label={t('common.loading')} />}
      {label === null && <FirstLabel record={record} canManage={canManage} refresh={refresh} />}
      {label && <CurrentLabel key={label.id} record={record} label={label} canManage={canManage} refresh={refresh} />}
    </Page>
  );
}
