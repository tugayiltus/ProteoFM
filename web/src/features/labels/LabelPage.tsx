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
import { useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { isAllowedIn } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SampleMark } from '../../shell/SampleMark';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { Waiting } from '../assets/Waiting';
import { assetAddress, useAsset, useOrgId, useRefreshAssets, type AssetDetails } from '../assets/assets';
import { useLabel, useLabelDrawing, writeLabelCode } from './labels';

type LabelItem = components['schemas']['LabelItem'];

const PREVIEW_WIDTH = 240;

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

function CurrentLabel({ asset, label, canManage }: { asset: AssetDetails; label: LabelItem; canManage: boolean }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const orgId = useOrgId();
  const refresh = useRefreshAssets();
  const { data: source, error } = useLabelDrawing(asset.id, label.id);
  const create = useCreateLabel(asset.id);
  const revoke = () => unwrap(api.POST('/api/v1/orgs/{orgId}/labels/{id}/revoke', { params: { path: { orgId, id: label.id } } })).finally(refresh);
  return (
    <>
      <ProblemBanner error={error} />
      {!source && !error && <Spinner label={t('common.loading')} />}
      {source && <img src={source} alt={t('labels.title', { name: asset.name })} width={PREVIEW_WIDTH} />}
      {source && <PrintedLabel source={source} />}
      <MetadataList>
        <MetadataListItem label={t('labels.code')}>{writeLabelCode(label.code)}</MetadataListItem>
        <MetadataListItem label={t('labels.createdAt')}>{dateTime(label.createdAt)}</MetadataListItem>
      </MetadataList>
      <HStack gap={2} wrap="wrap">
        <Button label={t('labels.print')} variant="primary" isDisabled={!source} onClick={() => window.print()} />
        {canManage && <ConfirmButton label={t('labels.renew')} question={t('labels.renewQuestion')} onConfirm={create} />}
        {canManage && <ConfirmButton label={t('labels.revoke')} question={t('labels.revokeQuestion')} onConfirm={revoke} />}
      </HStack>
    </>
  );
}

function useCreateLabel(assetId: string) {
  const orgId = useOrgId();
  const refresh = useRefreshAssets();
  return () => unwrap(api.POST('/api/v1/orgs/{orgId}/assets/{id}/labels', { params: { path: { orgId, id: assetId } } })).finally(refresh);
}

function FirstLabel({ asset, canManage }: { asset: AssetDetails; canManage: boolean }) {
  const { t } = useTranslation();
  const create = useMutation({ mutationFn: useCreateLabel(asset.id) });
  return (
    <>
      <ProblemBanner error={create.error} />
      <EmptyState
        title={t('labels.none')}
        headingLevel={2}
        actions={canManage && <Button label={t('labels.create')} variant="primary" isLoading={create.isPending} onClick={() => create.mutate()} />}
      />
    </>
  );
}

function OneLabel({ asset }: { asset: AssetDetails }) {
  const { t } = useTranslation();
  const canManage = isAllowedIn(useSignedIn(), 'ManageLabels', asset.facilityId);
  const { data: label, error } = useLabel(asset.id);
  return (
    <Page title={t('labels.title', { name: asset.name })} actions={<Link href={assetAddress(asset.id)}>{t('assets.back')}</Link>}>
      {asset.isSample && <HStack><SampleMark /></HStack>}
      <Text type="body">{t('labels.help')}</Text>
      <ProblemBanner error={error} />
      {label === undefined && !error && <Spinner label={t('common.loading')} />}
      {label === null && <FirstLabel asset={asset} canManage={canManage} />}
      {label && <CurrentLabel key={label.id} asset={asset} label={label} canManage={canManage} />}
    </Page>
  );
}

/** The printed code of one asset. */
export default function LabelPage() {
  const { id = '' } = useParams();
  const { data, error } = useAsset(id);
  return data ? <OneLabel key={id} asset={data} /> : <Waiting error={error} />;
}
