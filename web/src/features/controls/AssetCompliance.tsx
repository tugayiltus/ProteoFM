import { Button } from '@astryxdesign/core/Button';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetEntry, type AssetDetails } from '../assets/assets';
import type { Target } from './AssetChoice';
import { CalibrationDialog } from './CalibrationDialog';
import { CertificateDialog } from './CertificateDialog';
import { ControlDialog } from './ControlDialog';
import { useCalibrations, useCertificates, useControls, type View } from './controls';
import { Notice } from './labels';
import { CalibrationTable, CertificateTable, ControlTable } from './tables';

type AssetView = Exclude<View, 'lastControls'>;

interface Props { asset: AssetDetails; onNew: (() => void) | null }

/** One of the three lists, with its pages and the way to add an entry. */
function Records<T>({ view, action, query: { data, error }, page, onPage, onNew, children }: {
  view: AssetView; action: string;
  query: { data: { items: T[]; total: number } | undefined; error: Error | null };
  page: number; onPage: (page: number) => void;
  /** Null for whoever may only read. */
  onNew: (() => void) | null;
  children: (items: T[], label: string) => ReactNode;
}) {
  const { t } = useTranslation();
  const label = t(`checks.views.${view}`);
  return (
    <SettingsGroup title={label}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <Text color="secondary">{t(`checks.none.${view}`)}</Text>}
      {data && data.items.length > 0 && children(data.items, label)}
      {data && data.total > PAGE_SIZE && (
        <Pagination label={t('checks.pages', { list: label })} page={page} onChange={onPage} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
      {onNew && <HStack><Button label={action} onClick={onNew} /></HStack>}
    </SettingsGroup>
  );
}

function Controls({ asset, onNew }: Props) {
  const { t } = useTranslation();
  const [page, setPage] = useState(1);
  const query = useControls({ asset: asset.id, page });
  return (
    <Records view="controls" action={t('checks.newControl')} query={query} page={page} onPage={setPage} onNew={onNew}>
      {(items, label) => <ControlTable label={label} items={items} isOfAsset />}
    </Records>
  );
}

function Certificates({ asset, onNew }: Props) {
  const { t } = useTranslation();
  const [page, setPage] = useState(1);
  const query = useCertificates({ asset: asset.id, page });
  return (
    <Records view="certificates" action={t('checks.newCertificate')} query={query} page={page} onPage={setPage} onNew={onNew}>
      {(items, label) => <CertificateTable label={label} items={items} isOfAsset />}
    </Records>
  );
}

function Measurements({ asset, onNew }: Props) {
  const { t } = useTranslation();
  const [page, setPage] = useState(1);
  const query = useCalibrations({ asset: asset.id, page });
  return (
    <Records view="measurements" action={t('checks.newMeasurement')} query={query} page={page} onPage={setPage} onNew={onNew}>
      {(items, label) => <CalibrationTable label={label} items={items} isOfAsset />}
    </Records>
  );
}

/** The controls, the certificates and the measurements of one asset. */
export function AssetCompliance({ asset }: { asset: AssetDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const [open, setOpen] = useState<AssetView | null>(null);
  const target: Target = { site: asset.facilityId, asset: assetEntry(t, asset) };
  const canManage = asset.isActive && isAllowedIn(account, 'ManageAssets', asset.facilityId);
  // Technicians and planners see work, and they are the ones who may measure.
  const canMeasure = asset.isActive && isAllowedIn(account, 'ViewWorkOrders', asset.facilityId);
  const close = () => setOpen(null);
  useFocusAfter(open !== null);
  return (
    <VStack gap={6}>
      <Notice />
      <Controls asset={asset} onNew={canManage ? () => setOpen('controls') : null} />
      <Certificates asset={asset} onNew={canManage ? () => setOpen('certificates') : null} />
      <Measurements asset={asset} onNew={canMeasure ? () => setOpen('measurements') : null} />
      {open === 'controls' && <ControlDialog target={target} onClose={close} />}
      {open === 'certificates' && <CertificateDialog target={target} onClose={close} />}
      {open === 'measurements' && <CalibrationDialog target={target} onClose={close} />}
    </VStack>
  );
}
